// 在项目根目录运行 node ArtSource/HUD/ChainAttack-Reference/export.cjs。
// 以 1152×720 的选人画面为布局基准。仅生成静态图形，头像和数字沿用角色资源。
const sharp = require('../../../Tools/UIArt/node_modules/sharp');
const path = require('node:path');
const fs = require('node:fs');
const dir = path.resolve(__dirname,'../../../Assets/Content/Source/RawArtAssets/UI/Sprite/ChainAttack');
fs.mkdirSync(dir,{recursive:true});
function draw(name, w, h, body, scale = 2) {
    const svg = '<svg xmlns="http://www.w3.org/2000/svg" width="'+w*4+'" height="'+h*4+'" viewBox="0 0 '+w+' '+h+'">'+body+'</svg>';
    return sharp(Buffer.from(svg)).resize(w*scale,h*scale).png().toFile(path.join(dir,name+'.png'));
}
function ramp(id, colors, vertical=false) {
    return '<linearGradient id="'+id+'" '+(vertical?'x2="0%" y2="100%"':'')+'>'+colors.map((c,i)=>
        '<stop offset="'+i/(colors.length-1)+'" stop-color="'+c+'"/>').join('')+'</linearGradient>';
}
const paths=[
 'M0 141H119V123H35Q0 123 0 89V36Q0 0 38 0H183V57H65V75H149Q183 75 183 109V164Q183 200 147 200H0Z',
 'M188 0H249V140H267V42H325V140H343V0H404V171Q404 200 375 200H188Z',
 'M409 0H476V200H409Z',
 'M481 0H655V63H602V200H534V63H481Z',
 'M832 0V64H727V136H832V200H698Q660 200 660 162V38Q660 0 699 0Z',
 'M837 0H903V70H947V0H1013V200H947V130H903V200H837Z'
].join(' ');
function mouse(active) {
    const ink=i=>i===active?'#fff126':'#484957';
    return '<rect x="2" y="1" width="14" height="18" rx="7" stroke="#51505b" stroke-width=".7" fill="#080911"/>'+
        '<path fill="'+ink(0)+'" d="M7.4 3Q3.8 4 3.8 8.9H7.4Z"/><path fill="'+ink(1)+'" d="M10.6 3Q14.2 4 14.2 8.9H10.6Z"/>'+
        '<rect x="8.2" y="4.2" width="1.6" height="5.8" rx=".8" fill="'+ink(2)+'"/>';
}
async function exportArt(){
    await draw('Switch',1080,210,'<defs>'+ramp('silver',['#ffffff','#acbed4','#f2f6ff','#8e9aab','#ffffff'],true)+
        '</defs><g transform="translate(62 5) skewX(-16)"><path d="'+paths+'" stroke="#e3efff" stroke-width="3" fill="url(#silver)" fill-opacity=".46"/></g>',1);
    await draw('Disc',128,128,'<circle cx="64" cy="64" r="63.8" fill="white"/>');
    await draw('Ring',144,144,'<defs>'+ramp('fire',['#fff799','#ffbd45','#ff9535','#ffd465'],true)+
        '</defs><circle cx="72" cy="72" r="65" stroke="#ff792a" opacity=".36" stroke-width="14" fill="none"/>'+
        '<circle cx="72" cy="72" r="65" stroke="url(#fire)" stroke-width="10" fill="none"/>',4);
    await draw('Track',424,18,'<rect x="1" y="1" width="422" height="16" rx="8" fill="#070919" fill-opacity=".64" stroke="#02030b" stroke-width="2"/>');
    await draw('Charge',420,14,'<defs>'+ramp('fill',['#be005b','#ff2930','#ff6400','#ff2930','#be005b'])+
        '</defs><rect width="420" height="14" rx="7" fill="url(#fill)"/>');
    await draw('Lettering',288,10,Array.from('CHAINATTACK',(c,i)=>
        '<text x="'+(5+27.8*i)+'" y="9" font-family="Impact,Arial" font-weight="900" font-size="10" text-anchor="middle" fill="white" transform="skewX(-10)">'+c+'</text>').join(''),4);
    await draw('Colon',8,30,'<path fill="white" d="M3 7H8L7 13H2ZM1 18H6L5 24H0Z"/>',3);
    for (const [i,n] of ['Left','Right','Middle'].entries()) await draw(n,18,20,mouse(i),4);
    await draw('Cancel',100,20,'<g font-family="Microsoft YaHei,SimHei" font-size="13" font-weight="bold" text-anchor="middle" fill="#ffffff"><text x="23" y="15">点按</text><text x="77" y="15">取消</text></g>',3);
}
exportArt().catch(e=>{console.error(e);process.exitCode=1;});
