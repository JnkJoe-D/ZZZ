// 在项目根目录运行 node ArtSource/HUD/PartyStatus-v01/export.cjs。仅输出到母稿目录。
const fs = require('node:fs');
const path = require('node:path');
const sharp = require('../../../Tools/UIArt/node_modules/sharp');
const out = path.join(__dirname, 'Export');
fs.mkdirSync(out, {recursive: true});
const file = name => path.join(out, name + '.png');
const ink = '#000000';
const canvas = (width,height) => sharp({create:{width,height,channels:4,background:'#00000000'}});
async function draw(name,w,h,shape,colors) {
    const stops = colors.map((c,i)=>`<stop offset="${i/(colors.length-1)}" stop-color="${c}"/>`).join('');
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${w*4}" height="${h*4}" viewBox="0 0 ${w} ${h}">
    <defs><linearGradient id="strip">${stops}</linearGradient></defs>
    <path d="${shape}" fill-rule="evenodd" fill="url(#strip)"/></svg>`;
    await sharp(Buffer.from(svg)).resize(w,h).png().toFile(file(name));
}
// 统一字高，保留母稿的斜率，滤掉透明背景里的低强度杂点。6 × 2，每格 48 × 64。
async function digits() {
    const source = path.join(__dirname,'Source','Digits.png');
    const bounds = [[109,61,261,274],[511,61,178,274],[792,61,268,274],[1149,61,258,274],[1500,61,255,274],[1853,61,261,274],
        [100,406,275,277],[485,406,250,277],[836,406,274,277],[1209,406,264,277],[1605,406,175,277]];
    const parts = [];
    for(const [i,[left,top,width,height]] of bounds.entries()) {
        const w = i===1 ? 30 : i===10 ? 31 : 44;
        const mask = await sharp(source).extract({left,top,width,height}).extractChannel('alpha').threshold(160).raw().toBuffer();
        // 缩小前为字腔留出采样余量，保证 6、8、9 在 20 高度仍可辨。
        const small = await sharp(mask,{raw:{width,height,channels:1}}).greyscale().dilate(7).raw().toBuffer();
        const a = await sharp(small,{raw:{width,height,channels:1}}).greyscale()
            .resize(w,60,{fit:'fill'}).raw().toBuffer();
        const input = await sharp({create:{width:w,height:60,channels:3,background:'#ffffff'}})
            .joinChannel(a,{raw:{width:w,height:60,channels:1}}).png().toBuffer();
        parts.push({input,left:48*(i%6)+Math.floor((48-w)/2),top:64*Math.floor(i/6)+2});
    }
    await canvas(288,128).composite(parts).png().toFile(file('HealthDigits'));
}
// 分层切图母稿按导出像素原样收纳。实际显示位置以 Unity 正式预制体为准。
async function layers() {
    const psd = require('../../../Tools/UIArt/node_modules/ag-psd');
    const assert = require('node:assert/strict');
    const pixels = (width,height,data = new Uint8ClampedArray(width*height*4)) => ({width,height,data});
    psd.initializeCanvas(() => { throw Error('需要 RGBA 数据'); }, pixels);
    const layout = [['PartyPlate',16,16],['Pause',720,23],['FrontHealthTrack',16,115],['FrontHealth',16,168],
        ['FrontEnergyTrack',16,225],['FrontEnergy',16,255],['ReserveHealthTrack',16,301],['ReserveHealth',16,333],
        ['ReserveEnergyTrack',170,301],['ReserveEnergy',170,333],['ReserveDecibelTrack',280,301],['ReserveDecibel',280,333],
        ['HealthDigits',484,153]];
    const children=[],parts=[];
    for(const [name,left,top] of layout) {
        const {data,info:{width,height}}=await sharp(file(name)).ensureAlpha().raw().toBuffer({resolveWithObject:true});
        children.push({name,left,top,imageData:pixels(width,height,new Uint8ClampedArray(data))});
        parts.push({input:file(name),left,top});
    }
    const width=816,height=368;
    const imageData=pixels(width,height,new Uint8ClampedArray(await canvas(width,height).composite(parts).raw().toBuffer()));
    const buf=psd.writePsdBuffer({width,height,children,imageData},{noBackground:true});
    const parsed=psd.readPsd(buf,{useImageData:true});
    assert.equal(parsed.children.length,layout.length);
    parsed.children.forEach((layer,i)=>assert.deepEqual(layer.imageData.data,children[i].imageData.data));
    fs.writeFileSync(path.join(__dirname,'PartyStatus.psd'),buf);
}
async function run() {
    // 以原始 180 × 64 头像为基准。底板的凹口和右端斜角固定，只拉伸中间的直线段。
    await draw('PartyPlate',680,82,'M46 0H669Q684 0 678 15L665 45Q661 55 650 55H376Q364 55 359 65L355 73Q350 82 340 82H12Q-4 82 2 66L26 13Q32 0 46 0Z',[ink,ink]);
    await draw('Pause',78,64,'M33 0H73Q80 0 77 8L54 57Q51 64 43 64H5Q-2 64 1 57L24 7Q27 0 33 0Z M34 12H44L25 52H15Z M53 12H63L44 52H34Z',['#636363','#717171']);
    const hp='M24 0H403Q410 0 407 7L406 9Q404 14 398 14H165Q153 14 148 25L145 31Q141 38 133 38H6Q-2 38 1 31L12 7Q15 0 24 0Z';
    await draw('FrontHealthTrack',408,38,hp,['#404040','#393939']);
    await draw('FrontHealth',408,38,hp,['#00ff69','#64ff39','#baff10','#dfff00']);
    const bar=(w,h)=>`M${h*.7} 0H${w-4}Q${w+1} 0 ${w-.5} 4L${w-h*.4} ${h-4}Q${w-h*.55} ${h} ${w-h*.81} ${h}H4Q-1 ${h} .5 ${h-4}L${h*.37} 4Q${h*.45} 0 ${h*.7} 0Z`;
    for (const [id,w,h,colors] of [
        ['FrontEnergy',244,16,['#ff899d','#fa9dac','#fa8bac']],
        ['ReserveHealth',128,14,['#00ff69','#99ff19','#daff00']],
        ['ReserveEnergy',78,16,['#ff9fc7','#ce9eff','#6490fc']],
        ['ReserveDecibel',46,16,['#ffce1d','#ff9b26','#ff7842']]]) {
        await draw(id+'Track',w,h,bar(w,h),['#474747','#414141']);
        await draw(id,w,h,bar(w,h),colors);
    }
    await digits();
    await layers();
    await sharp(file('HealthDigits')).flatten({background:'#111111'}).resize(192).png().toFile(path.join(__dirname,'GlyphCheck.png'));
}
run().catch(e=>{ console.error(e); process.exitCode=1; });
