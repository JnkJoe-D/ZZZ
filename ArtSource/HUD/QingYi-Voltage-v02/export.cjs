// 用项目现有工具链将 AI 母图按原片的槽宽与内框比例拆为四层。
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const sharp = require('../../../Tools/UIArt/node_modules/sharp');
const psd = require('../../../Tools/UIArt/node_modules/ag-psd');
const dataFor = (width,height,data = new Uint8ClampedArray(width*height*4)) => ({width,height,data});
psd.initializeCanvas(() => { throw Error('需要 RGBA 数据'); }, dataFor);
const dir = path.join(__dirname,'Export');
const source = key => path.join(__dirname,'Source',key+'.png');
const marker = path.join(__dirname,'../../../Assets/Content/Source/RawArtAssets/UI/Sprite/Icon/Bar/IconRoleSPPointGrey.png');
const canvas = (width,height) => sharp({create:{width,height,channels:4,background:'#00000000'}});
const part = (file,left,top,width,height,w,h) => sharp(file)
    .extract({left,top,width,height}).resize(w,h,{fit:'fill'}).png().toBuffer();

// AI 母图的槽口偏宽。保留端盖、压凹的边线与空槽，按参考比例九切缩放。
async function track() {
    const sx=[30,233,1939,2142], sy=[255,312,412,469];
    const dx=[0,69,435,504], dy=[0,32,64,96];
    const pieces=[];
    for(let i=0;i<3;i++) for(let j=0;j<3;j++) {
        const input=await part(source('Track'),sx[i],sy[j],sx[i+1]-sx[i],sy[j+1]-sy[j],dx[i+1]-dx[i],dy[j+1]-dy[j]);
        pieces.push({input,left:dx[i],top:dy[j]});
    }
    return canvas(504,96).composite(pieces).png().toBuffer();
}

async function main(){
    fs.mkdirSync(dir,{recursive:true});
    // 填充只取色带内部，避开模型输出的溢光和杂边。两种填充共用满量程坐标。
    const sprites=[
        ['Background',await track(),0,0,false],
        ['FillBlue',await part(source('Blue'),24,343,2124,38,360,24),72,36,true],
        ['FillGold',await part(source('Gold'),40,334,2092,56,360,24),72,36,false],
        ['Threshold',await part(marker,0,0,28,34,64,88),310,4,false]
    ];
    const children=[],visible=[];
    for(const [name,input,left,top,hidden] of sprites){
        const {data,info:{width,height}}=await sharp(input).ensureAlpha().raw().toBuffer({resolveWithObject:true});
        children.push({name,left,top,hidden,imageData:dataFor(width,height,new Uint8ClampedArray(data))});
        if(!hidden)visible.push({input,left,top});
        fs.writeFileSync(path.join(dir,name+'.png'),input);
    }
    const imageData=dataFor(504,96,new Uint8ClampedArray(await canvas(504,96).composite(visible).raw().toBuffer()));
    const bytes=psd.writePsdBuffer({width:504,height:96,children,imageData},{noBackground:true});
    const check=psd.readPsd(bytes,{useImageData:true});
    assert.equal(check.children.length,4);
    check.children.forEach((layer,i)=>{
        for(const key of ['left','top','name','hidden']) assert.equal(layer[key],children[i][key]);
        assert.deepEqual(layer.imageData.data,children[i].imageData.data);
    });
    fs.writeFileSync(path.join(dir,'QingYi-Voltage.psd'),bytes);
    // 内嵌纹理让本地浏览器在 file 协议下也能上传 WebGL，不需要本地服务器。
    const art = Object.fromEntries(sprites.map(([key, png]) => [key, 'data:image/png;base64,' + png.toString('base64')]));
    const html = fs.readFileSync(path.join(__dirname, 'preview.template.html'),'utf8');
    fs.writeFileSync(path.join(__dirname, 'Preview.html'),html.replace('application/json">{}</script>', 'application/json">'+JSON.stringify(art)+'</script>'), 'utf8');
    console.log('四层 PSD 已回读，图层坐标、可见性与像素一致。');
}
main().catch(e=>{console.error(e);process.exitCode=1});
