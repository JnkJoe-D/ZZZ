// 离线导出透明计数格。源图共用画布，不单独裁边或重画轮廓。
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const sharp = require('sharp');
const psd = require('ag-psd');

const pixelData = (width, height, data = new Uint8ClampedArray(width * height * 4)) =>
    ({ width, height, data });
psd.initializeCanvas(() => { throw Error('需要 RGBA 数据'); }, pixelData);

async function read(input, file = input) {
    const buffer = Buffer.isBuffer(input) ? input : fs.readFileSync(input);
    const image = sharp(buffer);
    const meta = await image.metadata();
    assert(meta.format === 'png' && meta.hasAlpha && meta.width === meta.height,
        file + ' 需要方形透明 PNG');
    const rgba = await image.toColourspace('srgb').raw().toBuffer();
    const side = meta.width;
    let filled = 0, transparent = 0, edge = 0;
    for (let i = 0; i < side * side; i++) {
        const a = rgba[4 * i + 3];
        if (a < 8) transparent++;
        if (a < 128) continue;
        filled++;
        if (i < side || i >= side * (side - 1) || i % side === 0 || i % side === side - 1) edge++;
    }
    assert(transparent && filled && !edge, file + ' 透明、主体或画布边缘异常');
    return { buffer, rgba, side, metrics: { side, filled, transparent, edge,
        sha256: crypto.createHash('sha256').update(buffer).digest('hex') } };
}

// 用半透明阈值比较同画布上的占用区域，检出状态切换时的几何漂移。
function overlap(a, b) {
    assert.equal(a.side, b.side, '空亮画布必须相同');
    let common = 0, union = 0;
    for (let i = 3; i < a.rgba.length; i += 4) {
        const x = a.rgba[i] >= 128, y = b.rgba[i] >= 128;
        if (x && y) common++;
        if (x || y) union++;
    }
    return common / union;
}

const names = ['slot', 'on', 'accent'];
async function slices(sources, size, scale) {
    const result = {};
    for (const key of names) {
        const side = scale * (key === 'accent' ? size.star : size.side);
        assert(side <= sources[key].side, '原图分辨率不足');
        const png = await sharp(sources[key].buffer).resize(side, side).png().toBuffer();
        const pixels = await sharp(png).raw().toBuffer();
        result[key] = { png, side, imageData: pixelData(side, side, new Uint8ClampedArray(pixels)) };
    }
    return result;
}

function arrange(art, size, scale, count, value) {
    const width = size.width * scale, height = size.height * scale;
    const children = [];
    function place(key, name, x, y, hidden) {
        const { side, imageData } = art[key];
        const left = x * scale, top = y * scale;
        assert(left >= 0 && top >= 0 && left + side <= width && top + side <= height, name + ' 越界');
        children.push({ name, left, top, imageData, hidden });
    }
    for (let i = 0; i < count; i++) {
        const x = size.x + i * size.pitch;
        place('slot', 'Empty ' + (i + 1), x, size.y, i < value);
        place('on', 'Charged ' + (i + 1), x, size.y, i >= value);
    }
    place('accent', 'Full', size.starX, size.starY, value !== count);
    return { width, height, children };
}

function flatten({ width, height, children }) {
    return sharp({ create: { width, height, channels: 4, background: '#00000000' } })
        .composite(children.filter(l => !l.hidden).map(({ left, top, imageData: im }) =>
            ({ left, top, input: Buffer.from(im.data), raw: { width: im.width, height: im.height, channels: 4 } })));
}

async function master(layout) {
    const data = await flatten(layout).raw().toBuffer();
    const imageData = pixelData(layout.width, layout.height, new Uint8ClampedArray(data));
    const out = psd.writePsdBuffer({ ...layout, imageData }, { noBackground: true });
    const decoded = psd.readPsd(out, { useImageData: true });
    assert.equal(decoded.width, layout.width);
    assert.equal(decoded.height, layout.height);
    assert.equal(decoded.children.length, layout.children.length);
    decoded.children.forEach((layer, i) => {
        const orig = layout.children[i];
        for (const key of ['name', 'left', 'top', 'hidden'])
            assert.equal(layer[key], orig[key], layer.name + ' ' + key);
        assert.deepEqual(layer.imageData.data, orig.imageData.data, layer.name + ' 像素不一致');
    });
    return out;
}

// 可选回导。使用第一格的两种状态和独立高光作母版，忽略其它重复格的显隐。
async function fromLayers(file, size, count, minOverlap) {
    const bytes = fs.readFileSync(file);
    const doc = psd.readPsd(bytes, { useImageData: true, skipCompositeImageData: true });
    assert(doc.width === size.width * 8 && doc.height === size.height * 8 &&
        doc.bitsPerChannel === 8 && doc.colorMode === 3, '需要相同尺寸的 RGB/8 PSD');
    assert.equal(doc.children.length, count * 2 + 1, '请保留平铺分层结构');
    const result = {};
    for (const [key, name] of [['slot', 'Empty 1'], ['on', 'Charged 1'], ['accent', 'Full']]) {
        const matches = doc.children.filter(l => l.name === name);
        assert.equal(matches.length, 1, '需要唯一的图层 ' + name);
        const layer = matches[0], im = layer.imageData;
        assert(im && !layer.mask && !layer.effects && !layer.clipping && !layer.vectorMask &&
            !layer.adjustment && !layer.placedLayer && layer.opacity === 1 && layer.blendMode === 'normal',
            name + ' 需要普通、不透明度 100% 的独立像素图层，请先将效果栅格化');
        const star = key === 'accent';
        const side = 8 * (star ? size.star : size.side);
        const x = layer.left - 8 * (star ? size.starX : size.x);
        const y = layer.top - 8 * (star ? size.starY : size.y);
        assert(x >= 0 && y >= 0 && x + im.width <= side && y + im.height <= side, name + ' 超出原格位');
        // Photoshop 存盘可能去除图层的透明留边，按图层偏移恢复共用画布。
        const buffer = await sharp(Buffer.from(im.data), { raw: { width: im.width, height: im.height, channels: 4 } })
            .extend({ left: x, top: y, right: side - im.width - x, bottom: side - im.height - y,
                background: '#00000000' }).png().toBuffer();
        result[key] = await read(buffer, name);
    }
    assert(overlap(result.slot, result.on) >= minOverlap, 'PSD 中的空亮格错位');
    return result;
}

async function build(manifest, dest, edited) {
    const cfg = JSON.parse(fs.readFileSync(manifest, 'utf8'));
    const { count, sizes, minOverlap } = cfg;
    assert(Number.isSafeInteger(count) && count > 0 && count <= 32);
    assert(minOverlap > 0 && minOverlap <= 1);
    assert(sizes.length && new Set(sizes.map(s => s.name)).size === sizes.length);
    const source = {}, report = { name: cfg.name, sources: {}, layouts: [] };
    for (const key of names) {
        source[key] = await read(path.resolve(path.dirname(manifest), cfg[key]));
        report.sources[key] = source[key].metrics;
    }
    report.overlap = overlap(source.slot, source.on);
    assert(report.overlap >= minOverlap, '空亮轮廓重叠率不足 ' + report.overlap);
    const files = new Map();
    for (const s of sizes) {
        assert(/^[a-z][a-z0-9_-]*$/i.test(s.name));
        for (const key of ['width','height','side','pitch','x','y','star','starX','starY'])
            assert(Number.isSafeInteger(s[key]) && s[key] >= 0 && s[key] <= 1024, key);
        assert(s.pitch >= s.side && s.side && s.star, '格位重叠或尺寸异常');
        const prefix = s.name + '/';
        const input = edited ? await fromLayers(path.join(edited, s.name, 'Layers.psd'), s, count, minOverlap) : source;
        for (const scale of [1, 2, 8]) {
            const art = await slices(input, s, scale);
            if (scale === 8) {
                const doc = arrange(art, s, scale, count, count);
                files.set(prefix + 'Layers.psd', await master(doc));
                report.layouts.push({ ...s, layers: doc.children.length, masterScale: scale,
                    input: edited ? 'PSD' : 'PNG', overlap: overlap(input.slot, input.on),
                    sha256: crypto.createHash('sha256').update(files.get(prefix + 'Layers.psd')).digest('hex') });
                continue;
            }
            for (const key of names)
                files.set(prefix + key + '@' + scale + 'x.png', art[key].png);
            if (scale === 1) {
                const checks = [];
                for (let value = 0; value <= count; value++) {
                    const doc = arrange(art, s, 1, count, value);
                    const visible = doc.children.filter(l => !l.hidden);
                    assert.equal(visible.filter(l => l.name.startsWith('Charged')).length, value);
                    assert.equal(visible.length, count + Number(value === count));
                    const input = await flatten(doc).png().toBuffer();
                    for (const left of [8, 24 + s.width]) checks.push({ input, left, top: 6 + value * (s.height + 6) });
                }
                const w = s.width + 16, h = (s.height + 6) * (count + 1) + 6;
                const light = await sharp({ create: { width: w, height: h, channels: 3, background: '#deddd6' } }).png().toBuffer();
                files.set(prefix + 'Check.png', await sharp({ create: { width: w * 2, height: h, channels: 3, background: '#202533' } })
                    .composite([{ input: light, left: w, top: 0 }, ...checks]).png().toBuffer());
            }
        }
    }
    // 全部断言完成后再写新目录，拒绝覆盖已调过的 PSD。
    fs.mkdirSync(dest);
    for (const s of sizes) fs.mkdirSync(path.join(dest, s.name));
    for (const [file, data] of files) fs.writeFileSync(path.join(dest, file), data, { flag: 'wx' });
    fs.writeFileSync(path.join(dest, 'report.json'), JSON.stringify(report, null, 4) + '\n', { flag: 'wx' });
    console.log('导出完成', dest, '轮廓重叠率', report.layouts.map(l => l.overlap.toFixed(5)));
}

if (require.main === module) {
    const [manifest, dest, edited] = process.argv.slice(2);
    assert(manifest && dest, 'node export.cjs <layout.json> <新目录> [PSD目录]');
    build(manifest, dest, edited).catch(error => { console.error(error.message); process.exitCode = 1; });
}
module.exports = { build, arrange };
