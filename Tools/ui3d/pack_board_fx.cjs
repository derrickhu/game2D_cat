// Pack the four transparent renders. The two glints share a single atlas
// entry so a whole column can sample both even if Ui3DCore spans pages.
const path = require('node:path');
const sharp = require('sharp');
const root = path.resolve(__dirname, '../..');
const sheet = path.join(root, 'ArtSource/BoardFx/clouds-and-glints.png');
const art = path.join(root, 'Assets/DressSort');
const atlas = path.join(art, 'AtlasSources/Ui3D');
function cut(left, top, width, height) {
    return sharp(sheet).extract({left, top, width, height});
}
async function pack() {
    const {width, height, hasAlpha} = await sharp(sheet).metadata();
    if (!hasAlpha || width !== 1254 || height !== 1254) throw new Error('Check sprite bounds on the new sheet.');
    await cut(32, 106, 576, 432).resize(384, 288).png().toFile(path.join(atlas, 'fx_vfx_puff.png'));
    await cut(720, 158, 432, 360).resize(288, 240).png().toFile(path.join(art, 'Art/Ui/Game/fx_puff.png'));
    const glints = await Promise.all([318, 936].map(async (cx, i) => ({
        input: await cut(cx - 276, 651, 552, 552).resize(192, 192).png().toBuffer(),
        left: i * 192, top: 0,
    })));
    await sharp({create: {width:384, height:192, channels:4, background:'#00000000'}})
        .composite(glints).png().toFile(path.join(atlas, 'hem_twinkle.png'));
}
pack().catch(e => {console.error(e);process.exitCode = 1;});
