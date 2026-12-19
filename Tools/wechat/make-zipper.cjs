// Rebuild the game UI sprites with Node + sharp. Units are 720 × 1280 canvas pixels.
// The 496-wide stitched tape is baked into both covers. Its centre is left for
// WXGameKit's fill or the Unity zipper teeth, which need exactly the same opening.
const sharp = require('sharp');
const path = require('node:path');
const ui = path.join(__dirname, '../../Assets/DressSort/AtlasSources/Ui3D');
const gold = '#a54616';
const metal = 'url(#metal)';
function gradient(id, colours, diagonal = false) {
  return `<linearGradient id="${id}" x2="${diagonal ? 1 : 0}" y2="1">${colours.split(' ').map((color, i, a) =>
    `<stop offset="${i/(a.length-1)}" stop-color="#${color}"/>`).join('')}</linearGradient>`;
}
const defs = [
  gradient('metal', 'fffbd7 ffdf62 e89220 ffef95 ffb737 f38c10', true),
  gradient('glaze', 'fffaba ffd454 f99a24'),
  gradient('tape', 'fffefe fff6e6 fce7d3 fff4e1 f3b797'),
  gradient('inset', '784568 ae6684 e09ab5'),
  gradient('satin', 'fc5087 ff87ab f83e73 ea1857 bd174e'),
  gradient('mint', 'c0fff1 60e2d0 10afa8 0e828e'),
  gradient('ribbon', '17868a 66efdd 099499', true)
].join('');
function rect(x,y,w,h,r,fill,stroke='none',width=1) {
  return `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}" fill="${fill}" stroke="${stroke}" stroke-width="${width}"/>`;
}
function button(x,y,r) {
  return `<g transform="translate(${x} ${y}) rotate(17) scale(${r/14})">
    <circle cy="2" r="14" fill="#84354b" opacity=".58"/>
    <circle r="14" fill="${metal}" stroke="${gold}" stroke-width="1.25"/>
    <circle r="10.3" fill="url(#glaze)" stroke="#be6b20" stroke-width="1.25"/>
    <path d="M-10 -6 Q-6 -13 2 -12" fill="none" stroke="white" stroke-width="2" stroke-linecap="round"/>
    ${[-4,4].flatMap(a=>[-4,4].map(b=>`<circle cx="${a}" cy="${b}" r="2.35" fill="#983721"/>`)).join('')}
    <path d="M-4 -4L4 4 M-4 4L4 -4" stroke="#fff9e6" stroke-width="2.2" stroke-linecap="round"/>
  </g>`;
}
function bow() {
  const wing = `<path d="M-1 2 Q-9 23 -24 29 L-24 20 -33 19 Q-17 13 -12 1Z" fill="url(#ribbon)" stroke="#166577" stroke-width="1.4"/>
    <path d="M1 -6 Q-30 -33 -34 -12 Q-40 24 -17 16 L1 8Z" fill="url(#mint)" stroke="#185d75" stroke-width="1.5"/>
    <path d="M-6 -5 Q-31 -25 -31 -8" fill="none" stroke="#defff3" stroke-width="2.5" stroke-linecap="round"/>
    <path d="M-6 4 Q-38 -10 -31 11 Q-26 20 -6 4" fill="#087981"/><path d="M-6 4 Q-31 0 -30 10 Q-24 16 -6 4" fill="#0f596a"/>`;
  return `<g transform="translate(42 38) rotate(-9)">${wing}<g transform="scale(-1 1)">${wing}</g>${button(0,1,12)}</g>`;
}
const track = [
  rect(30,21,437,45,22,'#62458766'),
  rect(30,18,437,44,22,'url(#tape)','#af5371',1.5),
  '<path d="M52 23H451 M52 56H451" stroke="#d26180" stroke-width="2.3" stroke-linecap="round" stroke-dasharray="5 5"/>',
  rect(47,28,402,25,10,'#fffaf4'),
  rect(48,29,400,22,8,'url(#inset)','#8f3e68',1.5),
  rect(52,31,392,18,5,'#80547c'),
  ...Array.from({length:48},(_,i)=>rect(57+i*8,31,6,4,1.7,'#efc6cc')+rect(57+i*8,45,6,4,1.7,'#fbdee0')),
  bow(),button(461,40,15)
].join('');
const teeth = [
  rect(0,0,384,18,0,'url(#satin)'),
  ...Array.from({length:48},(_,i)=>rect(1+8*i,3,5.9,6.8,1.7,'#fff5d9')+rect(4+8*i,9,5.9,6.2,1.7,'#ffc078'))
].join('');
const slider = [
  '<path d="M-13 -12Q-13 -18 -6 -17L9 -15Q18 -13 17 -7L17 8Q18 14 9 15L-6 17Q-13 18 -13 11Z" fill="url(#metal)" stroke="#924415" stroke-width="2"/>',
  rect(-7,-12,16,24,6,'#d27312','#fffcaf',1.7),
  rect(-5,-9,12,17,5,'url(#glaze)','#ad5220',1.2),
  '<path d="M-9 -12L9 -10" stroke="white" stroke-width="2.4" stroke-linecap="round"/>'
].join('');
const charm = `<rect x="-5" y="-4" width="10" height="22" rx="5" stroke="#8f4715" fill="url(#glaze)" stroke-width="1.4"/>
<path d="M-2 -1V12" stroke="#fffdea" stroke-width="2.4" stroke-linecap="round"/>
<path d="M0 17C-17 -1 -36 23 0 45C36 23 17 -1 0 17Z" fill="url(#metal)" stroke="#a24c14" stroke-width="1.5"/>
<path d="M0 21C-14 5 -27 23 0 40C27 23 14 5 0 21Z" fill="url(#satin)" stroke="#d05c19" stroke-width="1.25"/>
<g fill="#fffde5"><path d="M-6 31 Q0 20 6 31 Q7 34 0 33 Q-7 34 -6 31"/><ellipse cx="-7" cy="25" rx="2" ry="2.6"/><circle cy="23.5" r="2.5"/><ellipse cx="7" cy="25" rx="2" ry="2.6"/></g>`;
function raster(name, viewBox, contents, factor, folder=ui) {
  const [x,y,w,h] = viewBox;
  const svg=`<svg xmlns="http://www.w3.org/2000/svg" viewBox="${x} ${y} ${w} ${h}" width="${w*factor}" height="${h*factor}"><defs>${defs}</defs>${contents}</svg>`;
  return sharp(Buffer.from(svg)).png().toFile(path.join(folder,name+'.png'));
}
Promise.all([
  raster('zip-tape',[0,0,496,80],track,3,__dirname),
  // The cover retains a static bow for fallback. Redraw the same silhouette above the moving teeth.
  raster('launch_bow',[0,0,84,80],bow(),3),
  raster('launch_teeth',[0,0,384,18],teeth,2),
  raster('launch_zip',[-20,-20,40,40],slider,4),
  raster('launch_heart',[-22,-6,44,54],charm,4)
]).catch(e=>{console.error(e);process.exitCode=1;});
