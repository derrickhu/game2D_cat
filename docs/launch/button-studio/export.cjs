const fs=require('node:fs'),path=require('node:path');
const read=f=>fs.readFileSync(path.join(__dirname,f));
if(!process.argv[2])throw Error('请传入输出 html 文件路径');
const base=f=>'data:'+(f.endsWith('.wav')?'audio/wav':'image/png')+';base64,'+read(f).toString('base64');
const css=read('style.css').toString().replace(/url\(([\w./-]+\.png)\)/g,(_,f)=>'url('+base(f)+')');
const js=['game.js','ui.js'].map(f=>read(f).toString()).join('\n').replace(/src="(ui\/[\w_-]+\.png)"/g,(_,f)=>`src="${base(f)}"`);
const html=read('index.html').toString()
  .replace(/<link rel="preload".+\n/g,'')
  .replace('<link rel="stylesheet" href="style.css">',()=>`<style>${css}</style>`)
  .replace(/src="(ui\/[\w_-]+\.wav)"/g,(_,f)=>`src="${base(f)}"`)
  .replace(/<script src="game\.js".*<\/script>/,()=>`<script>${js}</script>`);
fs.writeFileSync(process.argv[2],html);
