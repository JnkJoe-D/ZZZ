// 从项目根目录运行 node ArtSource/HUD/Decibel-v01/export.cjs。输出试排和 Unity 用图集，均保存在美术目录。
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const sharp = require('../../../Tools/UIArt/node_modules/sharp');
const local = name => path.join(__dirname, name);
const dir = local('Proof');
fs.mkdirSync(dir, {recursive:true});
const sprites = new Map();
const px = n => Math.round(n * 1.44); // 录屏坐标 → 以 64 高头像换算的 2× 图
const canvas = (width,height,background='#00000000') =>
    sharp({create:{width,height,channels:4,background}});
const svg = (w,h,content) => Buffer.from(`<svg xmlns="http://www.w3.org/2000/svg" width="${px(w)*3}" height="${px(h)*3}" viewBox="0 0 ${w} ${h}">${content}</svg>`);
async function add(id,img,w,h) {
    const input = await img.resize(px(w),px(h),{fit:'fill'}).png().toBuffer();
    sprites.set(id,{input,width:px(w),height:px(h)});
}
// 源图按行分区，再根据不透明像素求字面包围盒。排除第一稿带常驻星芒的极字。
async function cut(file, rows) {
    const {data,info} = await sharp(local('Source/'+file+'.png')).raw().toBuffer({resolveWithObject:true});
    assert.deepEqual([info.width,info.height,info.channels],file==='Events'?[1536,1024,4]:[2172,724,4]);
    for (const [top,bottom,h,pieces] of rows) {
        for (const [id,from,to,w] of pieces) {
            let x0=to,x1=0,y0=bottom,y1=0;
            for(let y=top;y<bottom;y++) for(let x=from;x<to;x++) {
                if(data[(y*info.width+x)*4+3]<128) continue;
                x0=Math.min(x,x0); x1=Math.max(x,x1); y0=Math.min(y,y0); y1=Math.max(y,y1);
            }
            const width=x1-x0+1,height=y1-y0+1;
            assert(width>0 && height>0 && x0>from && x1<to-1,id);
            const alpha=Buffer.alloc(width*height);
            for(let y=0;y<height;y++) for(let x=0;x<width;x++)
                alpha[y*width+x]=data[((y0+y)*info.width+x+x0)*4+3]>=128?255:0;
            // 收拢二值化留下的细小缺口，保持数字内部的长斜槽。
            const raw={width,height,channels:1};
            const closed=await sharp(alpha,{raw}).greyscale().erode(1).dilate(1).raw().toBuffer();
            const img=sharp({create:{width,height,channels:3,background:'#fff'}})
                .joinChannel(closed,{raw:{width,height,channels:1}});
            await add(id,sharp(await img.png().toBuffer()),w,h);
        }
    }
}
async function prepare(){
    await cut('Rank',[
        [0,260,70,[['0',300,581,85],['1',584,765,59],['2',766,1031,84],['3',1032,1300,82],['4',1300,1548,76]]],
        [0,260,43,[['PTS',1549,2010,143]]],
        [260,550,113,[['Uproar',180,790,243],['Blasting',800,1350,237]]],
        [550,724,28,[['UPROAR',0,530,158],['BLASTING',540,1120,198],['MAXIMUM',1130,1740,199]]]
    ]);
    await cut('Extra',[
        [0,360,70,[['5',50,541,79],['6',541,960,76],['7',970,1300,67],['8',1300,1690,77],['9',1690,2150,76]]],
        [370,724,113,[['Maximum',80,720,235]]],
        [370,724,29,[['Chain',900,1590,69]]],
        [370,724,20,[['Times',1591,1788,24]]]
    ]);
    const shape=(id,w,h,d)=>add(id,sharp(svg(w,h,`<path d="${d}" fill="black"/>`)),w,h);
    await shape('RankPlate',270,138,'M70 0H247Q277 0 265 29L221 121Q213 138 196 138H22Q-8 138 3 110L47 16Q54 0 70 0Z');
    await shape('PointsPlate',438,96,'M55 0H300Q326 0 315 28H420Q444 28 434 52L420 82Q413 96 395 96H21Q-7 96 4 70L29 17Q36 0 55 0Z');
    await shape('LabelPlate',236,50,'M11 0H236Q226 0 220 13L211 32Q204 50 188 50H15Q-4 50 2 31Z');
    await add('Star',sharp(svg(64,64,'<path fill="white" d="M32 0Q34 27 37 27L64 32 37 36Q35 37 32 64Q29 37 27 36L0 32 27 27Q30 26 32 0"/>')),64,64);
    await add('Glow',sharp(svg(64,64,'<defs><radialGradient id="g"><stop stop-color="white"/><stop offset=".33" stop-color="white" stop-opacity=".36"/><stop offset="1" stop-color="white" stop-opacity="0"/></radialGradient></defs><circle cx="32" cy="32" r="32" fill="url(#g)"/>')),64,64);
}
async function atlas(production=false){
    const rects={}, parts=[];
    let x=4,y=4,line=0;
    for(const [id,{input,width,height}] of [...sprites].sort((a,b)=>b[1].height-a[1].height)){
        if(x+width+4>1024){ x=4;y+=line+8;line=0; }
        parts.push({input,left:x,top:y});
        rects[id]={x,y,width,height}; x+=width+8;line=Math.max(line,height);
    }
    const height=Math.ceil((y+line+4)/64)*64;
    const png=await canvas(1024,height).composite(parts).png().toBuffer();
    if(production){
        fs.writeFileSync(local('Decibel.png'),png);
        const slices=Object.entries(rects).map(([name,r])=>({name,...r}));
        fs.writeFileSync(local('Decibel.json'),JSON.stringify({width:1024,height,slices},null,2).replaceAll('\n','\r\n')+'\r\n','utf8');
    }else{
        fs.writeFileSync(local('SampleAtlas.png'),png);
        fs.writeFileSync(local('SampleAtlas.json'),JSON.stringify({origin:'top-left',scale:2,width:1024,height,rects},null,2).replaceAll('\n','\r\n')+'\r\n','utf8');
    }
    for(const [id,{x,y,width,height:h}] of Object.entries(rects)){
        const crop=await sharp(png).extract({left:x,top:y,width,height:h}).extractChannel('alpha').raw().toBuffer();
        assert(crop.equals(await sharp(sprites.get(id).input).extractChannel('alpha').raw().toBuffer()),id);
    }
    console.log('已回读',parts.length,'个切片',1024,height);
}
// 在共享坐标系中着色，避免每位数字都从渐变起点开始。
const bearings=[1,4,-1,3,5,4,7,18,6,7];
async function checkSpacing(){
    const rows=[];
    for(let k=0;k<10;k++){
        const {input,width,height}=sprites.get(String(k));
        const alpha=await sharp(input).extractChannel('alpha').raw().toBuffer();
        rows.push(Array.from({length:height},(_,y)=>{
            const line=alpha.subarray(y*width,(y+1)*width);
            return [line.findIndex(a=>a>=128),line.findLastIndex(a=>a>=128)];
        }));
    }
    let gap=Infinity;
    for(let a=0;a<10;a++) for(let b=0;b<10;b++){
        // 首位 1 的起点和进位量均增加 7，右侧净距不变。额外保留两次取整的余量。
        const step=(a===1?40:65)+bearings[b]-bearings[a];
        rows[a].forEach(([,right],y)=>{
            gap=Math.min(gap,Math.floor(step*1.44)+rows[b][y][0]-right-1);
        });
    }
    assert(gap>0,'相邻数字粘连');
    console.log('100 组数字的最小同行净距',gap,'px (2×)');
}
const cases=[
    ['Base','0340','','#f2f0f2','#8f8a8d'],
    ['Uproar','1000','UPROAR','#00ffbc','#00b8fa'],
    ['Blasting','2000','BLASTING','#ffde00','#bbff14'],
    ['Maximum','3000','MAXIMUM','#ff8600','#ffcc1b'],
    ['Chain2','3000','Chain','#ff6500','#ffbf10']
];
async function render([id,digits,label,c1,c2],save=true){
    const groups={plates:[],ink:[],sub:[],fx:[]};
    const place=async(group,key,x,y,w,h)=>{
        const s=sprites.get(key);
        const input=!w?s.input:await sharp(s.input).resize(px(w),px(h),{fit:'fill'}).png().toBuffer();
        groups[group].push({input,left:px(x+12),top:px(y+35)});
    };
    const rank=id==='Chain2'?'Maximum':id;
    const advances=Array.from(digits,(d,i)=>d==='1'?(i===0?47:40):65);
    const shift=advances.reduce((a,b)=>a+b)-260;
    if(label){
        await place('plates','RankPlate',0,0);
        await place('ink',rank,rank==='Blasting'?19:13,12);
        const event=label==='Chain';
        await place('plates','LabelPlate',218,88,event?160:rank==='Uproar'?202:240,50);
        await place('sub',label,228,96);
        if(event){
            await place('sub','Times',293,104);
            await place('sub','2',316,96,29,29);
        }
    }
    await place('plates','PointsPlate',235,0,438+shift,96);
    // 按斜向轮廓确定字面偏移，横跨相邻矩形的笔画仍要留黑缝。
    let pen=248;
    for(let i=0;i<4;i++){
        const digit=digits[i];
        const offset=digit==='1' && i===0?11:bearings[Number(digit)];
        await place('ink',digit,pen+offset,13);
        pen+=advances[i];
    }
    await place('ink','PTS',510+shift,40);
    if(label){
        const [x,y,r]=rank==='Uproar'?[547,3,30]:rank==='Blasting'?[423,92,54]:[548,5,42];
        await place('fx','Glow',x-r*.65,y-r*.65,r*1.3,r*1.3);
        await place('fx','Star',x-r*.63,y-r*.63,r*1.26,r*1.26);
        if(rank==='Maximum')await place('fx','Star',63,92,23,23);
    }
    const width=1000,height=300;
    const layers=[];
    for(const [key,pieces] of Object.entries(groups)){
        if(!pieces.length)continue;
        const mask=await canvas(width,height).composite(pieces).png().toBuffer();
        let input=mask;
        if(key!=='plates'){
            const vertical=id==='Base', fx=key==='fx';
            const a=fx?'#fff':c1,b=fx?'#ffff30':c2;
            const stops=vertical?'x1="0" y1="24%" x2="0" y2="57%"':'x1="4%" y1="74%" x2="98%" y2="32%"';
            const fill=Buffer.from(`<svg xmlns="http://www.w3.org/2000/svg" width="1000" height="300"><defs><linearGradient id="g" ${stops}><stop stop-color="${a}"/><stop offset="1" stop-color="${b}"/></linearGradient></defs><rect width="100%" height="100%" fill="url(#g)"/></svg>`);
            input=await sharp(fill).composite([{input:mask,blend:'dest-in'}]).png().toBuffer();
        }
        if(key==='fx'){
            const star=pieces[1], edge=(await sharp(star.input).metadata()).width;
            const size=Math.round(edge*0.68),inset=Math.round((edge-size)/2);
            const core=await sharp(star.input).resize(size).png().toBuffer();
            input=await sharp(input).composite([{input:core,left:star.left+inset,top:star.top+inset}]).png().toBuffer();
        }
        layers.push({input,left:0,top:0});
    }
    // 对照页取副标渐显的中间帧。交付的透明试排保留全亮，星形遮罩独立于字面。
    if(!save && (id==='Blasting'||id==='Uproar')){
        const alpha=await canvas(width,height,'#ffffff66').png().toBuffer();
        layers[2].input=await sharp(layers[2].input).composite([{input:alpha,blend:'dest-in'}]).png().toBuffer();
    }
    if(!save && (id==='Blasting'||id==='Maximum')){
        const r=id==='Blasting'?33:46;
        const mask=await sharp(sprites.get('Star').input).resize(px(r)).png().toBuffer();
        const black=await canvas(px(r),px(r),'#000').composite([{input:mask,blend:'dest-in'}]).png().toBuffer();
        layers.push({input:black,left:px((id==='Blasting'?200:119)+12-r/2),top:px((id==='Blasting'?49:68)+35-r/2)});
    }
    const png=await canvas(width,height).composite(layers).png().toBuffer();
    if(save)fs.writeFileSync(path.join(dir,id+'.png'),png);
    return {png,layers};
}
async function main(){
    await prepare();
    await checkSpacing();
    await atlas();
    await cut('Events',[
        [0,375,30,[['Assist',0,1536,135]]],
        [375,694,30,[['Break',0,1536,72]]],
        [694,1024,30,[['Anomaly',0,1536,136]]]
    ]);
    await atlas(true);
    const rows=[],details=[],breakdown=[];
    for(const [i,entry] of cases.entries()){
        const {png,layers}=await render(entry);
        const party=local('../PartyStatus-v01/Unity/Party-2-1200.png');
        rows.push({input:await sharp(party).extract({left:0,top:0,width:970,height:160}).png().toBuffer(),left:0,top:i*290});
        rows.push({input:await sharp(png).resize(500).png().toBuffer(),left:25,top:147+i*290});
        details.push({input:png,left:0,top:300*i});
        if(i===3)breakdown.push(...layers.map(({input},j)=>({input,left:0,top:300*j})));
    }
    const board=async(name,w,h,items)=>canvas(w,h,'#4d6a78').composite(items).png().toFile(local(name+'.png'));
    await board('Preview',970,1458,rows);
    await board('Large',1000,1500,details);
    await board('Layers',1000,1200,breakdown);
    // 左列直接引用录屏的稳定格，右列让同一组字面切片按录屏数字重新排版。
    const samples=[['intro',0,'0340'],['uproar',18,'1086'],['blasting',17,'2015'],['maximum',19,'3000'],['maximum',8,'3000']];
    const pairs=[];
    for(const [i,[file,index,digits]] of samples.entries()){
        const h=file==='maximum'?242:206;
        const image=await sharp(local('../DecibelDamage-Reference/'+file+'.jpg'))
            .extract({left:index%4*800+(i===0?12:11),top:Math.floor(index/4)*h+(h===242?27:3),width:694,height:200})
            .resize(500,144).png().toBuffer();
        const [id,,...rest]=cases[i];
        const {png}=await render([id,digits,...rest],false);
        pairs.push({input:image,left:0,top:152*i},{input:await sharp(png).resize(500).png().toBuffer(),left:510,top:152*i});
    }
    await board('Compare',1010,760,pairs);
    const swapped=await sharp(local('../PartyStatus-v01/Unity/Party-2-swap-1200.png')).extract({left:0,top:0,width:970,height:160}).png().toBuffer();
    await board('Swap',970,300,[{input:swapped,left:0,top:0},{...rows[7],top:147}]);
}
main().catch(error=>{console.error(error);process.exitCode=1;});
