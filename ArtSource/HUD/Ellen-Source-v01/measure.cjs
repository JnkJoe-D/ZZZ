// 只读测量本例的六槽整图。灰槽亮度与白图透明度只用于配准，不推断特效的时机。
const path = require('node:path');
const assert = require('node:assert/strict');
const sharp = require('../../../Tools/UIArt/node_modules/sharp');
const dir = path.resolve(__dirname, '../../../Assets/Content/Source/RawArtAssets/UI/Sprite/Icon/RoleStatus/Ellen');

async function read(name) {
    const { data, info } = await sharp(path.join(dir, 'EllenBullet' + name + '.png'))
        .ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    const { width, height } = info;
    return { width, height,
        alpha: (x, y) => data[4 * (y * width + x) + 3] / 255,
        gray: (x, y) => {
            const i = 4 * (y * width + x);
            // 原底板的灰槽约为 RGB 59，轮廓为黑色。
            return data[i + 3] / 255 * Math.min(1, (data[i] + data[i + 1] + data[i + 2]) / (3 * 59));
        }
    };
}

function fit(bg, piece, reference) {
    const width = bg.width, height = bg.height;
    const pixels = new Float64Array(width * height);
    let best = null;
    // 在六格等距、原尺寸和整数像素的假设下，枚举所有不越界的排布。
    for (let step = 1; step * 5 + piece.width <= width; step++) {
        for (let top = 0; top + piece.height <= height; top++) {
            for (let left = 0; left + step * 5 + piece.width <= width; left++) {
                pixels.fill(0);
                for (let k = 0; k < 6; k++) {
                    for (let y = 0; y < piece.height; y++) {
                        for (let x = 0; x < piece.width; x++) {
                            const i = (top + y) * width + left + k * step + x;
                            pixels[i] += (1 - pixels[i]) * piece.alpha(x, y);
                        }
                    }
                }
                let error = 0, intersection = 0, union = 0;
                for (let i = 0; i < pixels.length; i++) {
                    const a = pixels[i], b = reference(i % width, Math.floor(i / width));
                    error += (a - b) ** 2;
                    if (a >= 0.5 && b >= 0.5) intersection++;
                    if (a >= 0.5 || b >= 0.5) union++;
                }
                if (!best || error < best.error)
                    best = { left, top, step, error, intersection, union, iou: intersection / union };
            }
        }
    }
    return best;
}

(async () => {
    const [bg, point, light] = await Promise.all(['Bg', 'Point', 'PointLight'].map(read));
    assert.deepEqual([bg, point, light].map(p => [p.width, p.height]), [[104, 28], [16, 16], [28, 28]]);
    const fill = fit(bg, point, bg.gray);
    const silhouette = fit(bg, light, bg.alpha);
    console.log(JSON.stringify({ fill, silhouette }, null, 4));
    for (const [match, x, y] of [[fill, 7, 6], [silhouette, 1, 0]]) {
        assert.deepEqual([match.left, match.top, match.step], [x, y, 15]);
        assert(match.iou > 0.99, '形状与原测量结果不同，请重新检查实际纹理和试排坐标');
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
