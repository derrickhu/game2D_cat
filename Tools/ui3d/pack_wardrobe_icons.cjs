// node Tools/ui3d/pack_wardrobe_icons.cjs (requires sharp)
// Slice finished transparent artwork. The ID table, not art order in the
// game database, determines each crop. Never rebake level palettes or models.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const sharp = require('sharp');
const root = path.resolve(__dirname, '../..');
const dest = path.join(root, 'Assets/DressSort');
const dir = path.join(root, 'ArtSource/WardrobeIcons');
const pages = require(path.join(dir, 'pieces.json'));
const size = 2048, pitch = 170, tile = 164, cols = 12;

// Centre pixels can be transparent (halo, scarf, braids). Discover components
// across a whole page, then assign by bounds, avoiding hard grid-edge cuts.
function cuts(data, w, h) {
    const stride = Math.min(w,h)/3, columns = Math.round(w/stride);
    assert.equal(Math.round(h/stride)*columns, 12);
    const parts = [], seen = new Uint8Array(w*h), stack = new Int32Array(w*h);
    let n = 0;
    function add(idx) {
        if (!seen[idx] && data[idx*4+3] > 128) {
            seen[idx] = 1;
            stack[n++] = idx;
        }
    }
    for (let i=0;i<w*h;i++) {
        add(i);
        if (!n) continue;
        let x0=w,x1=0,y0=h,y1=0,count=0;
        while (n) {
            const j=stack[--n], x=j%w, y=(j/w)|0;
            x0=Math.min(x0,x); x1=Math.max(x1,x);
            y0=Math.min(y0,y); y1=Math.max(y1,y);
            count++;
            if (x) add(j-1);
            if (x+1<w) add(j+1);
            if (y) add(j-w);
            if (y+1<h) add(j+w);
        }
        if (count<100) continue;
        const index=Math.floor((x0+x1)/2/stride)+columns*Math.floor((y0+y1)/2/stride);
        assert(index>=0 && index<12);
        const box=parts[index] ??= {x0:w,y0:h,x1:0,y1:0,count:0};
        box.x0=Math.min(box.x0,x0); box.x1=Math.max(box.x1,x1);
        box.y0=Math.min(box.y0,y0); box.y1=Math.max(box.y1,y1);
        box.count+=count;
    }
    return Array.from({length:12},(_,i)=>{
        const b=parts[i];
        assert(b && b.count>stride*stride*.12, 'Missing icon '+i);
        const {x0,x1,y0,y1}=b;
        assert(x0>=3 && y0>=3 && x1<w-3 && y1<h-3,'Clipped '+i);
        for(const other of parts) {
            if (b===other) continue;
            assert(other && (x1+6<other.x0 || y1+6<other.y0 ||
                x0>other.x1+6 || y0>other.y1+6),'Inspect adjacent artwork '+i);
        }
        return {left:x0-3,top:y0-3,width:x1-x0+7,height:y1-y0+7};
    });
}

// Render these two dye variants from the same light and shadow colors as the doll.
// Preserve the pale clip, soft highlights and alpha of the sculpt. Each source has
// a different midtone, measured before packing. No runtime tint or extra textures.
const midtones = new Map([['hair_apricot',162], ['hair_caramel',141]]);
// These cards are direct renders from build_crown_hair.py --icons. Require
// all seven colours, so a missing render cannot bring back the red beret.
const sculpted = new Set(pages.slice(0,7).flatMap(row=>[row[3],row[5],row[7]]));
const styles = fs.readFileSync(path.join(dest,'Scripts/Data/WardrobeStyleCatalog.cs'),'utf8');
async function renderDye(id, tileImage) {
    const row = styles.split('\n').find(line => line.includes('"'+id+'"') && line.includes('(Hex('));
    const rgb = row?.match(/#[a-f0-9]{6}/ig);
    assert.equal(rgb?.length,2,'Missing hair dye '+id);
    const [light,shadow]=rgb.map(hex=>Buffer.from(hex.slice(1),'hex'));
    const {data,info}=await tileImage.raw().toBuffer({resolveWithObject:true});
    assert.equal(info.channels,4);
    const midpoint=midtones.get(id);
    const clamp=t=>Math.max(0,Math.min(1,t));
    for(let j=0;j<data.length;j+=4){
        if(!data[j+3]) continue;
        const [r,g,b]=data.subarray(j,j+3);
        const mask=clamp((r-b-38)/52);
        const v=(.299*r+.587*g+.114*b)/midpoint;
        const t=clamp((v-.48)/.57);
        const sheen=clamp((v-1.05)*1.52);
        for(let c=0;c<3;c++){
            const lit=(shadow[c]*(1-t)+light[c]*t)*Math.min(1,v*1.55);
            const dye=lit+(255-lit)*sheen;
            data[j+c]=Math.round(data[j+c]*(1-mask)+dye*mask);
        }
    }
    return sharp(data,{raw:{width:info.width,height:info.height,channels:4}});
}

async function pack(){
    const catalog=fs.readFileSync(path.join(root,'docs/balance/recipes.csv'),'utf8')
        .trim().split(/\r?\n/).slice(1).map(row=>row.split(','));
    const expected=new Map(catalog.map(row=>[row[0],row[2]]));
    const ids=pages.flat(), board=require(path.join(root,'ArtSource/BoardDresses/pieces.json')).flat();
    assert.equal(ids.length,144);
    assert.deepEqual(new Set([...ids,...board.map(x=>x.id)]),new Set(expected.keys()));
    assert.equal(expected.size,240);
    const layers=[];
    for (const [page,items] of pages.entries()){
        const src=path.join(dir,'page'+page+'.png');
        const {data,info}=await sharp(src).raw().toBuffer({resolveWithObject:true});
        assert.equal(info.channels,4);
        assert.equal(items.length,12);
        const boxes=cuts(data,info.width,info.height);
        for(const [slot,id] of items.entries()){
            assert.match(id,/^[a-z_0-9]+$/);
            assert.equal(expected.get(id),page<7?'Hair':page<10?'Wings':'Dress');
            const art=sculpted.has(id)
                ? sharp(path.join(dir,'sculpted',id+'.png'))
                : sharp(src).extract(boxes[slot]);
            let image=art.resize(tile,tile,
                {fit:'contain',background:'#0000'});
            if(midtones.has(id)) image=await renderDye(id, image);
            const input=await image.png().toBuffer();
            layers.push({input,left:7+slot*pitch,top:7+page*pitch});
        }
        console.log('checked',page,items[0]);
    }
    const png=await sharp({create:{width:size,height:size,channels:4,background:'#0000'}})
        .composite(layers).png({compressionLevel:9}).toBuffer();
    const entries=ids.map((id,i)=>'            { "'+id+'", '+i+' },');
    const code=['// Generated by Tools/ui3d/pack_wardrobe_icons.cjs. Display only.',
        'using System.Collections.Generic;','','namespace DressSort','{',
        '    static partial class WardrobeIcons','    {',
        '        const int Size = '+size+', Pitch = '+pitch+', Tile = '+tile+', Columns = '+cols+';',
        '        static readonly Dictionary<string, int> Slots = new Dictionary<string, int>',
        '        {',...entries,'        };','    }','}', ''].join('\n');
    fs.writeFileSync(path.join(dest,'Resources/WardrobeIcons.png'),png);
    fs.writeFileSync(path.join(dest,'Scripts/View/WardrobeIcons.Layout.cs'),code);
}
pack().catch(err=>{console.error(err);process.exitCode=1;});
