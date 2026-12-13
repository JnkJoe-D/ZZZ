// 青衣电压条，直接从用户视频的原尺寸截图拆层。只裁切、选区抠底，不生成新图案。
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const sharp = require('../../../Tools/UIArt/node_modules/sharp');
const psd = require('../../../Tools/UIArt/node_modules/ag-psd');
const pixelData = (width, height, data = new Uint8ClampedArray(width * height * 4)) => ({width, height, data});
psd.initializeCanvas(() => { throw Error('需要 RGBA 数据'); }, pixelData);
const dir = path.join(__dirname, 'Export');
const width = 84, height = 16;
const shots = {"Blue":38,"Charged":80.02,"Spent":80.62,"Idle":86.5,"Rising":131.8,"Flash":131.89,"Ready":132.18,"Over":135.57,"Fading":135.97,"Empty":137.8};
const parts = [
    // 名称、截图、槽内位置、原始宽高、默认隐藏。阈值的两枚三角保留在框内。
    ['EmptyTrack', 'Spent', 0, 0, 84, 16, false],
    ['ChargeBlue', 'Rising', 12, 5, 41, 6, false],
    ['ReadyTrack', 'Ready', 0, 0, 84, 16, true],
    ['OverGold', 'Over', 58, 3, 12, 10, true],
    ['ReadyFlash', 'Flash', 0, 0, 84, 16, true],
];

async function main() {
    fs.mkdirSync(dir, {recursive: true});
    const children = [];
    for (const [name, shot, left, top, w, h, hidden] of parts) {
        const frame = sharp(path.join(__dirname, 'Reference', shot + '.png'));
        const meta = await frame.metadata();
        assert(meta.width === 512 && meta.height === 104);
        const raw = {width: w, height: h, channels: 4};
        const data = await frame.extract({left: 76 + left, top: 72 + top, width: w, height: h}).ensureAlpha().raw().toBuffer();
        // 顶底中央的缺口是透出的场景。按 720p 多帧交集做边缘选区，保留两端和三角标记。
        if (w === width) for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
            const edge = Math.min(y, h - 1 - y);
            const side = Math.min(x, w - 1 - x);
            const marker = x >= 53 && x <= 60;
            if ((edge === 0 && (side < 2 || (side >= 19 && !marker))) ||
                (edge === 1 && side >= 23 && !marker)) data[(y * w + x) * 4 + 3] = 0;
        }
        await sharp(data, {raw}).png().toFile(path.join(dir, name + '.png'));
        children.push({name, left, top, hidden, imageData: pixelData(w,h,new Uint8ClampedArray(data))});
    }
    const merged = await sharp({create: {width,height,channels:4,background:'#00000000'}})
        .composite(children.filter(l => !l.hidden).map(({left,top,imageData:im}) => ({
            input:Buffer.from(im.data),raw:{width:im.width,height:im.height,channels:4},left,top
        }))).raw().toBuffer();
    const bytes = psd.writePsdBuffer({width,height,children,imageData:pixelData(width,height,new Uint8ClampedArray(merged))},
        {noBackground:true});
    const check = psd.readPsd(bytes,{useImageData:true});
    assert.equal(check.children.length,children.length);
    assert.equal(check.width,width);
    assert.equal(check.height,height);
    check.children.forEach((l,i)=>{
        for(const k of ['name','left','top','hidden']) assert.equal(l[k],children[i][k]);
        assert.deepEqual(l.imageData.data,children[i].imageData.data);
    });
    fs.writeFileSync(path.join(dir,'QingYi-Voltage.psd'),bytes);
    fs.writeFileSync(path.join(dir,'Slices.json'),JSON.stringify({
        referenceSize:[1280,720],hudCrop:[0,0,512,104],meterCrop:[76,72,width,height],
        track:[12,5,60,6], threshold:75, shots,
        layers:parts.map(([name,shot,x,y,w,h])=>({name,shot,rect:[x,y,w,h]}))
    },null,2)+'\n','utf8');
    console.log('PSD 84x16 · 5 层像素及挂点已回读');
}
main().catch(e=>{console.error(e);process.exitCode=1;});
