// 在项目根执行 node ArtSource/HUD/Damage-v01/export.cjs，只写入本目录。
const path = require('node:path');
const fs = require('node:fs');
const assert = require('node:assert/strict');
const sharp = require('../../../Tools/UIArt/node_modules/sharp');
const file = n => path.join(__dirname,n);
const save = (n,s) => fs.writeFileSync(file(n),s.replace(/\r?\n/g,'\r\n')+'\r\n','utf8');
const page = {width:1024,height:768,channels:4};
const atlas = Buffer.alloc(page.width*page.height*4);
const height = 80, pad = 12, radius = 8, line = height+pad*2;
const data = {
    width:page.width, height:page.height, origin:'top-left', faceHeight:height, pad, radius,
    normalHeight:40, critHeight:52, titleHeight:54, canvasScale:.72,
    styles:[
        {key:'Physical',font:'Physical',top:'#fff674',bottom:'#ffac00'},
        {key:'Electric',font:'Electric',top:'#70f4ff',bottom:'#168aff'},
        {key:'Neutral',font:'Physical',top:'#ffffff',bottom:'#d0dae9'},
        {key:'Assault',font:'Physical',top:'#fff676',bottom:'#ff9b00'},
        {key:'Ice',font:'Physical',top:'#f5fdff',bottom:'#9fddff'}
    ], fonts:[]
};
// 采集坐标取自两张透明母图。宽度为稳定字高 80 下的字面宽，不包含轮廓。
const input = [
    {key:'Physical', size:[1536,1024], widths:[52,34,46,50,51,51,52,45,54,51,30,166],
        rows:[[0,366,[0,398,620,900,1190,1536]], [366,730,[0,345,630,900,1190,1536]], [730,1024,[0,470,1536]]]},
    {key:'Electric', size:[2172,724], widths:[54,34,52,52,54,52,54,42,54,50,31],
        rows:[[0,370,[0,420,730,1080,1430,1800,2172]], [370,724,[0,395,730,1080,1460,1790]]]}
];
const glyphKeys = [...'0123456789!', 'Assault'];
function crop(d,w,l,t,r,b){
    let x0=r,x1=l,y0=b,y1=t;
    for(let y=t;y<b;y++) for(let x=l;x<r;x++) if(d[(y*w+x)*4+3]>=128){
        x0=Math.min(x,x0); x1=Math.max(x,x1); y0=Math.min(y,y0); y1=Math.max(y,y1);
    }
    assert(x0>l && x1<r-1 && y0>t && y1<b-1 && x1>x0);
    const width=x1-x0+1, h=y1-y0+1, mask=Buffer.alloc(width*h);
    for(let y=0;y<h;y++) for(let x=0;x<width;x++)
        mask[y*width+x]=d[((y0+y)*w+x0+x)*4+3]>=128?255:0;
    return sharp(mask,{raw:{width,height:h,channels:1}}).greyscale();
}
// 只扩张轮廓层，保留独立的字面 Alpha。每组先画所有黑边，再画全部字面。
function outline(face,w){
    const result=Buffer.alloc(face.length);
    for(let dy=-radius;dy<=radius;dy++) for(let dx=-radius;dx<=radius;dx++){
        const a=Math.min(1,radius+.5-Math.hypot(dx,dy));
        if(a<=0) continue;
        for(let y=pad;y<line-pad;y++) for(let x=pad;x<w-pad;x++){
            const i=y*w+x,j=i+dy*w+dx;
            result[j]=Math.max(result[j],Math.round(face[i]*a));
        }
    }
    return result;
}
function put(rect,mask,ink){
    const {x,y,w,h}=rect;
    assert(x>=0 && y>=0 && x+w<=page.width && y+h<=page.height);
    for(let j=0;j<h;j++) for(let i=0;i<w;i++){
        const offset=((y+j)*page.width+x+i)*4;
        atlas[offset]=atlas[offset+1]=atlas[offset+2]=ink;
        atlas[offset+3]=mask[j*w+i];
        if(i<3||j<3||i>=w-3||j>=h-3) assert.equal(mask[j*w+i],0);
    }
}
// 只扩大被笔画完全包围的字腔，缩小后仍能区分 0、6、8、9，保持原有外轮廓。
function openCounters(mask,w,weight){
    const outside=Buffer.alloc(mask.length);
    const queue=[];
    function add(i){
        if(!outside[i] && mask[i]<128){ outside[i]=1;queue.push(i); }
    }
    for(let i=0;i<w;i++){ add(i);add(mask.length-w+i); }
    for(let j=0;j<height;j++){add(j*w);add((j+1)*w-1);}
    for(let k=0;k<queue.length;k++){
        const i=queue[k];
        if(i%w) add(i-1);
        if(i%w<w-1) add(i+1);
        if(i>=w) add(i-w);
        if(i<mask.length-w) add(i+w);
    }
    const copy=Buffer.from(mask);
    for(let i=w+1;i<mask.length-w-1;i++){
        if(outside[i] || copy[i]>=128) continue;
        for(const j of [i-w,i-1,i+1,i+w]) mask[j]=Math.min(mask[j],Math.round(255-(255-copy[i])*weight));
    }
}
async function pack(source, row){
    const masks=new Map();
    const {info,data:pixels}=await sharp(file('Source/'+source.key+'.png')).raw().toBuffer({resolveWithObject:true});
    assert.deepEqual([info.width,info.height,info.channels],[...source.size,4]);
    const font={key:source.key,glyphs:[]};
    data.fonts.push(font);
    let x=5;
    for(const [t,b,edges] of source.rows) for(let k=0;k<edges.length-1;k++){
        const index=font.glyphs.length, symbol=glyphKeys[index], width=source.widths[index];
        const mask=await crop(pixels,info.width,edges[k],t,edges[k+1],b)
            .resize(width,height,{fit:'fill'}).raw().toBuffer();
        assert.equal(mask.length,width*height);
        if('0689'.includes(symbol)) openCounters(mask,width,symbol==='8'?1:.85);
        const w=width+pad*2, face=Buffer.alloc(w*line);
        for(let j=0;j<height;j++) mask.copy(face,(j+pad)*w+pad,j*width,(j+1)*width);
        const stroke=outline(face,w), y=8+row*248;
        const g={symbol,body:{x,y,w,h:line},edge:{x,y:y+116,w,h:line},advance:[]};
        put(g.body,face,255);put(g.edge,stroke,0);
        masks.set(g,face);
        font.glyphs.push(g);
        x+=w+4;
    }
    assert.equal(font.glyphs.length,source.widths.length);
    // 取同一行左右墨迹间的最小距离。字形互相穿插的斜体不能用包围盒直接相加。
    for(const left of font.glyphs) for(const right of font.glyphs){
        const edges=(glyph,y)=>masks.get(glyph).subarray(y*glyph.body.w,(y+1)*glyph.body.w);
        let extent=0;
        for(let y=pad;y<line-pad;y++){
            const last=edges(left,y).findLastIndex(a=>a>=128),first=edges(right,y).findIndex(a=>a>=128);
            if(last>=0 && first>=0) extent=Math.max(extent,last-first+1);
        }
        const gap=right.symbol==='!' ? (left.symbol==='!'?6:8) : source.key==='Electric'?7:8;
        left.advance.push(extent+gap);
    }
}

// 用项目现有 Noto Sans SC 的 SDF 字形排版，标题与数字的暴击标点独立。
const titles=[['Freeze','冻结','Ice'],['Shatter','碎冰','Ice'],['Shock','感电','Electric'],['Disorder','紊乱','Electric']];
async function packTitles(){
    const yaml=fs.readFileSync(file('../../../Assets/Content/Unity/Fonts/NotoSansSC-Regular SDF.asset'),'utf8');
    const texture=Buffer.from(/_typelessdata: ([0-9a-f]+)/i.exec(yaml)[1],'hex');
    assert.equal(texture.length,4096*4096);
    const characters=new Map([...yaml.matchAll(/m_Unicode: (\d+)\s+m_GlyphIndex: (\d+)/g)].map(m=>[+m[1],+m[2]]));
    const glyphs=new Map();
    for(const g of yaml.split('  - m_Index: ').slice(1)){
        const m=g.match(/^(\d+)[\s\S]*?m_GlyphRect:\s+m_X: (\d+)\s+m_Y: (\d+)\s+m_Width: (\d+)\s+m_Height: (\d+)/);
        if(m)glyphs.set(+m[1],m.slice(2).map(Number));
    }
    const bang=data.fonts[0].glyphs[10].body;
    data.titles=[];
    for(const [i,[symbol,word]] of titles.entries()){
        const w=248, face=Buffer.alloc(w*line);
        for(const [n,c] of [...word].entries()){
            const [x,y,gw,gh]=glyphs.get(characters.get(c.codePointAt(0)));
            const source=Buffer.alloc(gw*gh);
            for(let j=0;j<gh;j++)for(let k=0;k<gw;k++)
                source[j*gw+k]=texture[(y+gh-1-j)*4096+x+k];
            const mask=await sharp(source,{raw:{width:gw,height:gh,channels:1}})
                .resize(74,78,{fit:'fill'}).greyscale().raw().toBuffer();
            for(let j=0;j<78;j++)for(let k=0;k<74;k++){
                const dx=pad+n*79+k+Math.round((77-j)*.16);
                face[(pad+1+j)*w+dx]=Math.min(255,Math.max(0,(mask[j*74+k]-92)*7));
            }
        }
        for(const start of [183,206])for(let j=0;j<height;j++)for(let k=0;k<30;k++){
            const alpha=atlas[((bang.y+pad+j)*page.width+bang.x+pad+k)*4+3];
            const offset=(j+pad)*w+start+k;
            face[offset]=Math.max(face[offset],alpha);
        }
        const x=i*254+4;
        const title={symbol,body:{x,y:516,w,h:line},edge:{x,y:632,w,h:line}};
        put(title.body,face,255);
        put(title.edge,outline(face,w),0);
        data.titles.push(title);
    }
}

// 预览与字距核对直接读取打包后的 RGBA 数据。
function layout(key,text){
    const style=data.styles.find(s=>s.key===key),font=data.fonts.find(f=>f.key===style.font);
    const title=data.titles.find(t=>text.length===1 && t.symbol===text[0]);
    if(title)return {steps:[{glyph:title,x:0}],width:title.body.w,style};
    const ids=text.map(c=>font.glyphs.findIndex(g=>g.symbol===c));
    const steps=[];
    let x=0;
    for(let i=0;i<ids.length;i++){
        const glyph=font.glyphs[ids[i]];
        steps.push({glyph,x});
        if(i+1<ids.length) x+=glyph.advance[ids[i+1]];
    }
    return {steps,width:x+steps.at(-1).glyph.body.w,style};
}
const rgb=hex=>[1,3,5].map(i=>parseInt(hex.slice(i,i+2),16));
async function run(key,text,h){
    const {steps,width,style}=layout(key,text);
    const pixels=Buffer.alloc(width*line*4);
    const a=rgb(style.top), b=rgb(style.bottom);
    for(const layer of ['edge','body']) for(const {glyph,x} of steps){
        const r=glyph[layer];
        for(let y=0;y<line;y++) for(let col=0;col<r.w;col++){
            const alpha=atlas[((r.y+y)*page.width+r.x+col)*4+3]/255;
            if(!alpha) continue;
            const off=(y*width+x+col)*4;
            const z=pixels[off+3]/255*(1-alpha),t=Math.max(0,Math.min(1,(y-pad)/height));
            for(let c=0;c<3;c++){
                const color=layer==='body'?a[c]+t*(b[c]-a[c]):0;
                pixels[off+c]=Math.round((color*alpha+pixels[off+c]*z)/(alpha+z));
            }
            pixels[off+3]=Math.round((alpha+z)*255);
        }
    }
    const w=Math.round(width*h/height),size=Math.round(line*h/height);
    return {input:await sharp(pixels,{raw:{width,height:line,channels:4}}).resize(w,size,{fit:'fill'}).png().toBuffer(),w,h:size};
}
function center(sprite,x,y){
    return {input:sprite.input,left:Math.round(x-sprite.w/2),top:Math.round(y-sprite.h/2)};
}
async function board(name,width,h,items,bg='#344657'){
    await sharp({create:{width,height:h,channels:4,background:bg}}).composite(items).png().toFile(file(name+'.png'));
}
// 格号从 0 开始。坐标为单格内的稳定读数中心，预览保持原片像素。
const refs=[
    ['physical',9,405,197,'Physical','218',40],
    ['fade',14,209,200,'Physical','342',40],
    ['critical',9,237,140,'Physical','535!!',52],
    ['electric',3,291,258,'Electric','120',40],
    ['electric',11,270,125,'Electric','179',40],
    ['shockcrit',11,259,216,'Electric','131!!',52],
    ['assault',6,338,263,'Physical','10076',52]
];
async function proof(){
    const parts=[], samples=[];
    for(const [i,[fileName,index,cx,cy,key,word,h]] of refs.entries()){
        const image=sharp(file('../DecibelDamage-Reference/'+fileName+'.jpg'));
        const {width:w,height:sh}=await image.metadata(),fw=w/4,fh=sh/5;
        const rh=i===6?176:104,rw=224;
        const ref=await image.extract({left:index%4*fw+Math.min(fw-rw,cx-rw/2),top:Math.floor(index/4)*fh+cy-rh/2,width:rw,height:rh}).png().toBuffer();
        const top=110*i,y=top+rh/2;
        parts.push({input:ref,left:0,top});
        const x=112+232+Math.max(0,cx+rw/2-fw);
        parts.push(center(await run(key,[...word],h),x,y+(i===6?39:0)));
        if(i===6) parts.push(center(await run('Assault',['Assault','!','!'],54),x,y-37));
    }
    await board('Compare',456,836,parts);
    for(const [i,key] of ['Physical','Electric','Ice','Neutral'].entries()){
        const y=58+i*114;
        samples.push(center(await run(key,[...'0123456789'],40),171,y),
            center(await run(key,[...'179'],40),430,y),
            center(await run(key,[...'131!!'],52),623,y));
    }
    samples.push(center(await run('Assault',['Assault','!','!'],54),144,507),
        center(await run('Physical',[...'10076'],52),144,578),
        center(await run('Assault',['Assault','!','!'],54),377,507),
        center(await run('Physical',[...'10076!!'],52),377,578));
    for(const [x,y] of [[606,492],[663,548],[592,585]])samples.push(center(await run('Electric',[...'179'],40),x,y));
    await board('Preview',756,638,samples);
    const examples=[];
    for(const [i,[name,_,key]] of titles.entries()){
        const x=110+220*i;
        examples.push(center(await run(key,[name],54),x,48),
            center(await run(key,[...'3036'],50),x,112));
    }
    await board('Anomalies',880,166,examples);
}
function checkMetrics(){
    const used=Buffer.alloc(page.width*page.height);
    let pairs=0, slices=0, smallest=Infinity;
    for(const font of data.fonts){
        const digits=font.glyphs;
        for(const g of digits){
            assert.equal(g.advance.length,digits.length);
            for(const rect of [g.body,g.edge]){
                slices++;
                for(let j=0;j<rect.h;j++)for(let i=0;i<rect.w;i++){
                    const index=(j+rect.y)*page.width+rect.x+i;
                    assert(!used[index],'切片重叠');
                    used[index]=1;
                }
            }
            for(const [id,other] of digits.entries()){
                pairs++;
                const a=g.body,b=other.body;
                let distance=Infinity;
                for(let row=0;row<a.h;row++){
                    let end=-1,start=-1;
                    for(let i=a.w-1;i>=0;i--)if(atlas[((a.y+row)*page.width+a.x+i)*4+3]>=128){end=i;break;}
                    for(let i=0;i<b.w;i++)if(atlas[((b.y+row)*page.width+b.x+i)*4+3]>=128){start=i;break;}
                    if(start>=0 && end>=0)distance=Math.min(distance,g.advance[id]+start-end-1);
                }
                assert(distance>=6 && Number.isFinite(distance),'字面对之间净距过小');
                smallest=Math.min(distance,smallest);
            }
        }
    }
    for(const title of data.titles)for(const r of [title.body,title.edge]){
        slices++;
        for(let y=r.y;y<r.y+r.h;y++)for(let x=r.x;x<r.x+r.w;x++){
            const index=y*page.width+x;
            assert(!used[index],'标题切片重叠');
            used[index]=1;
        }
    }
    console.log('切片',slices,'字形配对',pairs,'最小同行净距',smallest,'px');
}
// 独立试排。嵌入切片数据，本地打开无需服务端，直接使用同目录图集。
function preview(model){
    const by=id=>document.getElementById(id);
    const atlas=new Image();
    const target=by('stage'),ctx=target.getContext('2d');
    const items=[['物理 218',0,218],['物理 342',0,342],['物理 535!!',0,535,true],['电伤 120',1,120],
        ['电伤 179',1,179],['电伤 131!!',1,131,true],['强击!! 10076',0,10076,false,true],['冰伤 179',4,179],['冰伤 911!!',4,911,true],['未知属性',2,1680]];
    function line(styleIndex,chars,h,cy){
        const style=model.styles[styleIndex],glyphs=model.fonts.find(f=>f.key===style.font).glyphs;
        const ids=chars.map(c=>glyphs.findIndex(g=>g.symbol===c));
        const off=[0];
        for(let i=1;i<ids.length;i++) off.push(off[i-1]+glyphs[ids[i-1]].advance[ids[i]]);
        const w=off.at(-1)+glyphs[ids.at(-1)].body.w,hh=glyphs[0].body.h;
        const surface=document.createElement('canvas');
        surface.width=w;surface.height=hh;
        const layer=surface.getContext('2d');
        const k=h/model.faceHeight,x=(target.width-w*k)/2,y=cy-hh*k/2;
        for(const part of ['edge','body']){
            layer.clearRect(0,0,w,hh);
            ids.forEach((id,i)=>{
                const r=glyphs[id][part];
                layer.drawImage(atlas,r.x,r.y,r.w,r.h,off[i],0,r.w,r.h);
            });
            if(part==='body'){
                layer.globalCompositeOperation='source-in';
                const g=layer.createLinearGradient(0,model.pad,0,model.pad+model.faceHeight);
                g.addColorStop(0,style.top);g.addColorStop(1,style.bottom);
                layer.fillStyle=g;layer.fillRect(0,0,w,hh);
            }
            ctx.drawImage(surface,x,y,w*k,hh*k);
        }
    }
    function draw(){
        if(!atlas.naturalWidth)return;
        const digits=by('value').value.replace(/[^0-9]/g,'').slice(0,10);
        by('value').value=digits;
        const crit=by('crit').checked, title=by('title').checked;
        const scale=Number(by('scale').value);
        ctx.fillStyle=by('bg').value;
        ctx.fillRect(0,0,target.width,target.height);
        ctx.imageSmoothingQuality='high';
        const mid=target.height/2;
        if(title)line(3,by('bang').checked?['Assault','!','!']:['Assault'],model.titleHeight*scale,mid-38*scale);
        by('bang').disabled=!title;
        const h=crit||title?model.critHeight:model.normalHeight;
        line(Number(by('style').value),[...(digits||'0')+(crit?'!!':'')],h*scale,mid+(title?38*scale:0));
        by('info').textContent='字面高约 '+(h*scale).toFixed(1)+' px · '+(crit?'数值暴击':'无暴击')+(title?' · 异常标题开启':'');
    }
    function apply([_,style,n,crit,title]){
        by('style').value=style;
        by('value').value=n;
        by('crit').checked=!!crit;
        by('title').checked=!!title;
        by('bang').checked=true;
        draw();
    }
    for(const sample of items){
        const button=document.createElement('button');
        button.textContent=sample[0];button.onclick=()=>apply(sample);
        by('samples').appendChild(button);
    }
    by('controls').addEventListener('input',draw);
    atlas.onload=draw;
    atlas.onerror=()=>by('info').textContent='请确认 Damage.png 与本页位于同一目录';
    atlas.src='Damage.png';apply(items[2]);
}
function writePreview(){
    const markup=`<!DOCTYPE html>
<html lang="zh-CN"><meta charset="UTF-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>04-D · 伤害跳字试排</title>
<style>
*{box-sizing:border-box}body{margin:0 auto;max-width:1040px;padding:4vh 20px;background:#10151a;color:#eff3f6;font:15px/1.6 system-ui,"Microsoft YaHei",sans-serif;color-scheme:dark}
h1{font-size:26px;margin:0 0 10px}p,output{color:#a7b7c6}small{color:#88e0ff;letter-spacing:2px}#samples,#controls{display:flex;align-items:center;flex-wrap:wrap;gap:9px;margin:14px 0}
button,input,select{accent-color:#70f4ff;border-radius:6px;font:inherit;background:#202932;color:inherit;border:1px solid #3b4652;padding:5px 9px}
input[type=color]{vertical-align:middle;padding:0}button{cursor:pointer}button:hover{border-color:#80def4}label{white-space:nowrap}canvas{display:block;width:980px;border-radius:9px}section{overflow:auto}a{color:#82d6ff}output{font-size:13px}
</style>
<small>E05 · 04-D</small><h1>伤害跳字试排</h1>
<div id="samples"></div><section><canvas id="stage" width="980" height="340"></canvas></section>
<div id="controls">
<label>样式 <select id="style"><option value="0">物理</option><option value="1">电伤</option><option value="4">冰伤</option><option value="2">中性</option></select></label>
<label>数值 <input id="value" size="10" maxlength="10" inputmode="numeric"></label>
<label><input id="crit" type="checkbox">暴击 !!</label>
<label><input id="title" type="checkbox">强击</label>
<label><input id="bang" type="checkbox">标题 !!</label>
<select id="scale" aria-label="字号"><option value="0.72">面板估算 0.72×</option><option value="1" selected>原片 1×</option><option value="2">放大 2×</option></select>
<label>底色 <input type="color" id="bg" value="#344657"></label></div>
<output id="info"></output><p>“强击”样例使用大号数值。独立切换标题叹号和数值暴击可检查排版，组合仅供美术试排。小屏可横向查看。</p>
<a href="Compare.png">录屏同值对照</a>　<a href="Preview.png">整套样字</a>　<a href="Anomalies.png">异常标题</a>　<a href="Damage.png">图集</a>
<script>(${preview.toString()})(${JSON.stringify(data)});</script></html>`;
    save('Preview.html',markup);
}
async function main(){
    await pack(input[0],0); await pack(input[1],1);
    await packTitles();
    await sharp(atlas,{raw:page}).png().toFile(file('Damage.png'));
    const decoded=await sharp(file('Damage.png')).raw().toBuffer();
    assert.deepEqual(decoded,atlas);
    save('Damage.json',JSON.stringify(data,null,2));
    checkMetrics();
    await proof();
    writePreview();
}
main().catch(e=>{console.error(e);process.exitCode=1;});
