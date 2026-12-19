// node Tools/wechat/verify-launch.mjs [--export] [--cdn]
// Exercise the same customEnv that the exported loader passes to requirePlugin.
// The host and isolated plugin are fakes. --cdn uses the actual CDN and output.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import https from 'node:https';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';

const dir = path.dirname(fileURLToPath(import.meta.url));
const output = path.join(dir, '../../wechat-minigame');
const kit = path.join(output, 'minigame/wx-game-kit');
const source = fs.readFileSync(path.join(dir, 'launch-download.js'), 'utf8');
const game = {};
const launch = vm.runInNewContext(source.replace('export default function', 'function') + '\nlaunchHost;', {
  console, setTimeout, clearTimeout, GameGlobal: game
});
const digest = b => createHash('md5').update(b).digest('hex');
const probe = 256 * 1024;
const block = 2 * 1024 * 1024;
const sample = Buffer.alloc(probe + 4 * block + 127);
for (let i = 0; i < sample.length; i += block) sample[i] = i / block;
const fixture = { launch: { data: { fileMD5: 'abcdef01', subPrefix: '/pack/' } },
  network: { dataFileCDN: 'https://example.invalid/game/' } };
const url = fixture.network.dataFileCDN + 'pack/abcdef01.data.bin.br?test=1';
const dest = 'wxfile://usr/kit/game.data';
const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

function fakeHost() {
  const show = new Set(), hide = new Set(), files = new Map();
  const io = {
    writeFile(o) { files.set(o.filePath, [Buffer.from(o.data)]); queueMicrotask(o.success); },
    appendFile(o) { files.get(o.filePath).push(Buffer.from(o.data)); queueMicrotask(o.success); },
    getFileInfo(o) {
      const data = Buffer.concat(files.get(o.filePath));
      queueMicrotask(() => o.success({ size: data.length, digest: digest(data) }));
    },
    rename(o) {
      files.set(o.newPath, files.get(o.oldPath)); files.delete(o.oldPath);
      queueMicrotask(o.success);
    },
    unlink(o) { files.delete(o.filePath); }
  };
  const host = {
    env: { USER_DATA_PATH: 'wxfile://usr' }, getFileSystemManager: () => io,
    onShow: f => show.add(f), offShow: f => show.delete(f),
    onHide: f => hide.add(f), offHide: f => hide.delete(f),
    hide: () => hide.forEach(f => f()), show: () => show.forEach(f => f()),
    cleaned() { assert.equal(show.size + hide.size, 0); assert(![...files.keys()].some(k => k.endsWith('.partial'))); },
    files, calls: [], ranges: [],
    downloadFile(o) {
      host.calls.push(o);
      queueMicrotask(() => o.success({ statusCode: 200, tempFilePath: 'native' }));
      return { abort() {} };
    },
    request(o) {
      const [, a, b] = o.header.Range.match(/^bytes=(\d+)-(\d+)$/).map(Number);
      host.ranges.push(a);
      const delay = a === probe ? 30 : 1;
      const timer = setTimeout(() => {
        const data = sample.subarray(a, b + 1);
        o.success({ statusCode: 206, data, header: { 'content-range': 'bytes ' + a + '-' + b + '/' + sample.length } });
      }, delay);
      return { abort() { clearTimeout(timer); o.fail({ errMsg: 'downloadFile:fail abort' }); } };
    }
  };
  return host;
}
const facade = wx => launch(wx, fixture, sample.length, digest(sample));
function start(api, props = {}) {
  let task;
  const events = [], progress = [];
  const result = new Promise(resolve => {
    task = api.downloadFile({ url, filePath: dest, ...props,
      success(r) { events.push('ok'); resolve(r); },
      fail(r) { events.push('fail'); resolve(r); },
      complete() { events.push('complete'); }
    });
    task.onProgressUpdate?.(e => progress.push(e.progress));
  });
  return { result, events, task, progress };
}

const cases = {
  async passThrough() {
    const wx = fakeHost(), api = facade(wx);
    assert.notEqual(wx.downloadFile, api.downloadFile);
    const opaque = {};
    wx.downloadFile = () => opaque;
    for (const args of [{ url: url.replace('abcdef01', 'abcdef02') }, { url: url.replace('example.', 'foreign.') },
      { url, header: { range: 'bytes=1-20' } }, { url: url.replace('.br?', '.br.extra?') }]) {
      assert.equal(api.downloadFile(args), opaque);
    }
    assert.equal(launch(wx, { ...fixture, launch: { data: { loadFromSubpackage: true } } }), wx);
    wx.cleaned();
  },
  async reordered() {
    const wx = fakeHost(), seen = [];
    const run = start(launch(wx, fixture, sample.length, digest(sample), n => seen.push(n)), { url: url.split('.br')[0] });
    assert.equal((await run.result).filePath, dest);
    assert.deepEqual(Buffer.concat(wx.files.get(dest)), sample);
    assert.deepEqual(run.events, ['ok', 'complete']);
    const offsets = [0, ...Array.from({ length: 5 }, (_, i) => probe + i * block)];
    assert.deepEqual(wx.ranges, offsets);
    assert.deepEqual(run.progress, [...offsets.slice(1), sample.length].map(n => Math.floor(100*n/sample.length)));
    assert.deepEqual(seen.map(n=>Math.floor(100*n)),run.progress);
    assert.equal(wx.calls.length, 0);
    wx.cleaned();
  },
  async boundedLookahead() {
    const wx = fakeHost(), get = wx.request;
    let release;
    wx.request = o => {
      if (o.header.Range.startsWith('bytes=' + probe + '-')) {
        release = () => get(o);
        return { abort() {} };
      }
      return get(o);
    };
    const run = start(facade(wx));
    for (let i = 0; !release && i < 50; i++) await wait(5);
    await wait(20);
    // A stalled first full block cannot make the whole file queue up in RAM.
    assert.deepEqual(wx.ranges, [0, probe + block, probe + 2 * block]);
    release();
    assert.equal((await run.result).statusCode, 200);
    assert.deepEqual(Buffer.concat(wx.files.get(dest)), sample);
    wx.cleaned();
  },
  async interruptedRange() {
    const wx = fakeHost(), get = wx.request;
    let once = true;
    wx.request = o => {
      if (once && o.header.Range.startsWith('bytes=' + probe + '-')) {
        once = false;
        wx.hide();
        queueMicrotask(() => o.fail({ errMsg: 'request:fail interrupted' }));
        return { abort() {} };
      }
      return get(o);
    };
    const run = start(facade(wx));
    await wait(650);
    assert.deepEqual(wx.ranges, [0]);
    wx.show(); wx.show();
    assert.equal((await run.result).statusCode, 200);
    assert.deepEqual(Buffer.concat(wx.files.get(dest)), sample);
    assert.equal(wx.ranges.length, 6);
    assert.equal(wx.calls.length, 0);
    wx.cleaned();
  },
  async sizeOnlyFileSystem() {
    for (const valid of [true, false]) {
      const wx = fakeHost(), get = wx.request;
      wx.getFileSystemManager().getFileInfo = o => o.success({ size: sample.length });
      wx.request = o => get({ ...o, success(res) {
        res.header.ETag = '"' + (valid ? digest(sample) : 'stale') + '"';
        o.success(res);
      } });
      const run = start(facade(wx));
      await run.result;
      assert.equal(wx.calls.length, valid ? 0 : 1);
      assert.equal(wx.files.has(dest), valid);
      wx.cleaned();
    }
  },
  async nativeInterrupted() {
    const wx = fakeHost();
    delete wx.request;
    const original = wx.downloadFile;
    let tries = 0;
    wx.downloadFile = o => {
      assert(o.timeout >= 300000);
      if (tries++) return original(o);
      wx.hide();
      queueMicrotask(() => o.fail({ errMsg: 'downloadFile:fail interrupted' }));
      return { abort() {} };
    };
    const run = start(facade(wx), { filePath: undefined });
    await wait(650); assert.equal(tries, 1);
    wx.show(); wx.show();
    assert.equal((await run.result).tempFilePath, 'native');
    assert.equal(tries, 2);
    assert.deepEqual(run.events, ['ok', 'complete']);
    wx.cleaned();
  },
  async tempAndQuota() {
    for (const hasSpace of [true, false]) {
      const wx = fakeHost(), fs = wx.getFileSystemManager(), append = fs.appendFile;
      let tries = 0, release;
      game.WXGameKit = {
        lifeCycle: {
          event: { ProcessedAsset: 'processed' },
          on(event, fn) { assert.equal(event, 'processed'); release = fn; },
          off(event, fn) { assert.equal(release, fn); release = null; }
        },
        fs: { cleanCache(n) { tries++; assert.equal(n, sample.length - probe); return Promise.resolve(1); } }
      };
      fs.appendFile = o => {
        if (tries && hasSpace) return append(o);
        queueMicrotask(() => o.fail({ errMsg: 'fs_appendFile:fail the maximum size of the file storage limit is exceeded' }));
      };
      const run = start(facade(wx), { filePath: undefined });
      const r = await run.result;
      assert.equal(tries, 1);
      assert.equal(wx.calls.length, hasSpace ? 0 : 1);
      if (hasSpace) {
        assert.deepEqual(Buffer.concat(wx.files.get(r.tempFilePath)), sample);
        release();
        assert.equal(release, null);
      } else assert.equal(r.tempFilePath, 'native');
      assert.deepEqual(run.events, ['ok', 'complete']);
      wx.cleaned();
      delete game.WXGameKit;
    }
  },
  async unsupportedOrCorrupt() {
    for (const issue of ['status', 'header', 'bytes', 'digest', 'write', 'domain']) {
      const wx = fakeHost(), original = wx.request;
      if (issue === 'write') wx.getFileSystemManager().appendFile = o => o.fail();
      wx.request = o => {
        if (issue === 'domain') throw new Error('domain not configured');
        return original({ ...o, success(res) {
          if (issue === 'status') res.statusCode = 200;
          if (issue === 'header') res.header['content-range'] = 'bytes 0-1/2';
          if (issue === 'bytes') res.data = res.data.subarray(1);
          if (issue === 'digest') { res.data = Buffer.from(res.data); res.data[0] ^= 1; }
          o.success(res);
        } });
      };
      const run = start(facade(wx));
      assert.equal((await run.result).tempFilePath, 'native');
      assert.deepEqual(run.events, ['ok', 'complete']);
      assert(!wx.files.has(dest));
      assert.equal(wx.calls.length, 1);
      wx.cleaned();
    }
  },
  async abortAndLateCallback() {
    const wx = fakeHost(), run = start(facade(wx));
    await wait(8);
    run.task.abort(); run.task.abort();
    assert.equal((await run.result).errMsg, 'downloadFile:fail abort');
    wx.show(); await wait(40);
    assert.deepEqual(run.events, ['fail', 'complete']);
    assert.equal(wx.calls.length, 0);
    wx.cleaned();
  },
  async bounded() {
    const wx = fakeHost();
    delete wx.request;
    let attempts = 0;
    wx.downloadFile = o => {
      attempts++;
      queueMicrotask(() => o.fail({ errMsg: 'downloadFile:fail timeout' }));
      return { abort() {} };
    };
    const run = start(facade(wx), { filePath: undefined });
    assert.match((await run.result).errMsg, /timeout/);
    assert.equal(attempts, 4);
    assert.deepEqual(run.events, ['fail', 'complete']);
    wx.cleaned();
  }
};

for (const [name, test] of Object.entries(cases)) {
  const timer = setTimeout(() => { throw Error('stuck: ' + name); }, 10000);
  await test();
  clearTimeout(timer);
  console.log('PASS', name);
}

// Exercise the real progress controller with a recording renderer. The plugin in
// DevTools emits numeric events (1=start, 2=end) and can deliver CallMain twice.
function checkZipLifecycle() {
  const src = fs.readFileSync(path.join(dir, 'launch-zip.js'), 'utf8');
  const body = src.slice(0, src.indexOf('function createDisplay(')).replace('export default function','function');
  const page = JSON.parse(fs.readFileSync(path.join(dir,'launch-page.json')));
  for (const cached of [false,true]) {
    let queued, time = 0, disposed = 0, hides = 0, hide, show;
    const frames = [], events = {}, images = [];
    const create = vm.runInNewContext(body+'\ncreateLaunchZip;', {
      console,
      requestAnimationFrame(fn) { queued = fn; return 1; },
      cancelAnimationFrame() { queued = null; },
      createDisplay() { return {
        draw(n, label) { assert.equal(disposed,0); frames.push([n,label]); },
        dispose() { disposed++; }
      }; }
    });
    const zip = create({
      onHide(fn) { hide=fn; }, onShow(fn) { show=fn; },
      offHide(fn) { assert.equal(hide,fn); hide=null; }, offShow(fn) { assert.equal(show,fn); show=null; },
      createImage() { const img={}; images.push(img); return img; }
    }, {width:1170,height:2532}, {loadingPage:page});
    zip.start({lifeCycle:{event:{LoadingPageReady:0,LoadAsset:1,ReadAsset:2,InstantiateWasm:3,
      ProcessedAsset:4,CallMain:5},on(e,fn){events[e]=fn;}},splash:{loadingPage:{hide(){hides++;}}}});
    const tick = () => { for(let i=0; i<18; i++) {const cb=queued; queued=null; cb(time+=40);} };
    events[0]({type:0}); events[1]({type:1});
    assert.equal(images.length,5);
    assert.match(images[4].src,/launch_bow[.]png$/);
    images.slice().reverse().forEach(img=>img.onload());
    tick();
    assert.equal(frames.at(-1)[0],0);
    if (!cached) {
      zip.onBytes(.64); tick();
      assert.equal(frames.at(-1)[0],48);
      hide(); queued(); show();
      zip.onBytes(.3); tick();
      assert.equal(frames.at(-1)[0],48);
      events[1]({type:2});
    } else events[2]({type:1});
    tick();
    assert.equal(frames.at(-1)[0],75);
    events[3]({type:2}); events[4]({type:0}); tick();
    assert.equal(frames.at(-1)[0],90);
    assert.equal(hides,1);
    const stale = queued;
    events[5]({type:1});
    const count = frames.length;
    events[5]({type:2}); stale(4000); zip.onBytes(1); zip.stop();
    assert.equal(queued,null); assert.equal(hide,null); assert.equal(show,null);
    assert.equal(disposed,1); assert.equal(frames.length,count);
    assert(frames.every(([n,label],i)=>n<=90 && (!i || frames[i-1][0]<=n) && !/[()（）]/.test(label)));
  }
  console.log('PASS zipper: cold, cache hit, pause, resume, duplicate CallMain, queued frame');
}
checkZipLifecycle();

// Exercise the actual draw path. A mocked draw in the lifecycle test cannot
// catch teeth or the moving tag painted over the bow at the left end.
function checkBowLayer() {
  const src = fs.readFileSync(path.join(dir, 'launch-zip.js'), 'utf8');
  const create = vm.runInNewContext(src.slice(src.indexOf('function createDisplay('))+'\ncreateDisplay;');
  const loadingPage = JSON.parse(fs.readFileSync(path.join(dir,'launch-page.json')));
  const calls = [];
  const context = new Proxy({
    drawImage(image, ...args) { calls.push([image.index, ...args]); }
  }, { get: (obj, key) => obj[key] ?? (() => true) });
  const hud = { getContext: () => context };
  const canvas = { getContext: () => context };
  const images = Array.from({length:5}, (_,index) => ({index, width:768, height:36}));
  const display = create({createCanvas:()=>hud}, canvas, {loadingPage, runtime:{contextConfig:{}}}, images);
  for (const value of [0,5,72,90,100]) {
    calls.length = 0;
    display.draw(value,'正在布置衣橱',1000);
    assert.deepEqual(calls.map(c => c[0]), value ? [1,2,3,4] : [2,3,4]);
    const [,x,y,width,height] = calls.at(-1);
    assert.deepEqual([x-hud.width/4, y+height/2, width, height],[-248,74,84,80]);
    assert(x>=0 && x+width<=hud.width/2);
  }
  display.dispose();
  console.log('PASS bow in front of teeth and charm at start, motion and handoff');
}
checkBowLayer();

// A mock requirePlugin can start even if the actual game.json lost its declaration.
// Check the host contract independently before exercising the download facade.
function checkPlugin(game, project, template) {
  assert.equal(project.compileType, 'game', 'WXGameKit requires a game project');
  const plugin = game.plugins?.WXGameKit;
  assert(plugin, 'missing WXGameKit in game.json');
  assert.equal(plugin.provider, template.provider, 'WXGameKit provider differs from installed SDK');
  assert.equal(plugin.version, template.version, 'WXGameKit version differs from installed SDK');
  assert(plugin.contexts?.some(c => c.type === 'isolatedContext'), 'WXGameKit requires isolatedContext');
}

function checkPluginManifest() {
  const gameDir = path.dirname(kit);
  const read = file => JSON.parse(fs.readFileSync(path.join(gameDir, file), 'utf8'));
  // The SDK JSON contains unquoted build-time placeholders outside the plugins block.
  const template = fs.readFileSync(path.join(dir,
    '../../Packages/com.qq.weixin.minigame/Runtime/wechat-default/game.json'), 'utf8');
  const spec = JSON.parse(template.replace(/:\s*\$ENABLE_IOSPERFORMANCEPLUS\b/, ': false')).plugins.WXGameKit;
  const game = read('game.json');
  const project = read('project.config.json');
  checkPlugin(game, project, spec);
  const original = game.plugins.WXGameKit;
  for (const bad of [undefined, { ...original, provider: '' }, { ...original, version: 'latest' },
    { ...original, contexts: [{ type: 'openDataContext' }] }]) {
    assert.throws(() => checkPlugin({ plugins: { WXGameKit: bad } }, project, spec), /WXGameKit/);
  }
  console.log('PASS WXGameKit static manifest against installed SDK', spec.version);
}

function checkLaunchPage(config) {
  const gameDir = path.dirname(kit);
  const project = path.dirname(output);
  const cover = JSON.parse(fs.readFileSync(path.join(project, 'loading-cover.json')));
  const page = config.loadingPage;
  const packaged = path.join(gameDir, page.materialConfig.backgroundImage);
  assert(fs.existsSync(packaged), 'Missing native WXGameKit background: ' + packaged);
  assert.deepEqual(page, JSON.parse(fs.readFileSync(path.join(dir, 'launch-page.json'))));
  assert(page.using && page.visible && !page.hideAfterCallMain && !page.iconConfig.visible);
  assert.equal(page.materialConfig.backgroundVideo, '');
  assert(!fs.existsSync(path.join(gameDir, 'images/loading.mp4')));
  assert(fs.readFileSync(packaged).equals(fs.readFileSync(path.join(project, cover.outputs.wechatCover))));
  assert(fs.statSync(path.join(project, cover.outputs.unityCover)).size > 0);
  assert(cover.logoPath && cover.logoPath !== cover.kvPath, 'title must be a separate layer');
  const title = fs.readFileSync(path.join(project, cover.logoPath));
  assert.equal(title.toString('ascii', 1, 4), 'PNG');
  assert.equal(title[25], 6, 'expected RGBA artwork with a transparent surround');
  const {maxWidth, maxHeight, centerY} = cover.logoLayout;
  assert(centerY > maxHeight / 2 && centerY + maxHeight / 2 < 0.26 * page.designHeight * 1.5,
    'keep the lettering clear of the character');
  assert.equal(page.scaleMode, 'NO_BORDER');
  const {barW, barH, barBottom, textH, barFillHex, textColorHex} = cover.barLayout;
  const bar = page.barConfig.style;
  const label = page.textConfig.style;
  assert.deepEqual([bar.width, bar.height, bar.bottom, bar.backgroundColor], [barW, barH, barBottom, barFillHex]);
  assert.deepEqual([label.height, label.bottom, label.color], [textH, barBottom + barH + 20, textColorHex]);
  for (const [w, h] of [[720, 1280], [1170, 2532], [1080, 2520]]) {
    const visible = page.designHeight * w / h;
    assert(visible >= label.width && visible > bar.width);
    assert(visible * 1.5 >= Math.max(maxWidth, cover.barLayout.slotWidthPx), 'cropped title or zipper');
    assert((page.designWidth - visible) / 2 < cover.badgeLayout.left / 1.5, 'cropped age label');
  }
  console.log('PASS WXGameKit launch artwork, handoff and layout');
}

async function checkExport(live) {
  checkPluginManifest();
  const config = JSON.parse(fs.readFileSync(path.join(kit, 'config.json')));
  checkLaunchPage(config);
  const name = config.launch.data.fileMD5 + '.data.bin.br';
  const remote = [config.network.dataFileCDN, config.launch.data.subPrefix, name.slice(0, -3)].filter(Boolean).join('/');
  const file = fs.readFileSync(path.join(output, 'webgl', name));
  const entry = fs.readFileSync(path.join(kit, 'plugin.js'), 'utf8');
  assert.equal(source, fs.readFileSync(path.join(kit, 'launch-download.js'), 'utf8'));
  assert.equal(entry.match(/import launchHost from '\.\/launch-download';/g)?.length, 1);
  assert(entry.includes("launchHost(wx, config, " + file.length + ", '" + digest(file) + "', zipper.onBytes)"));
  assert.equal(entry.match(/zipper\.start\(WXGameKit\)/g)?.length, 1);
  assert(entry.indexOf('zipper.start(') < entry.indexOf('new GameGlobal.WXGameKit.Loader'));
  const zipSource = fs.readFileSync(path.join(dir, 'launch-zip.js'), 'utf8');
  assert.equal(fs.readFileSync(path.join(kit,'launch-zip.js'), 'utf8'), zipSource);
  for (const sprite of ['launch_teeth','launch_zip','launch_heart','launch_bow']) {
    const original = fs.readFileSync(path.join(dir, '../../Assets/DressSort/AtlasSources/Ui3D', sprite+'.png'));
    assert(original.equals(fs.readFileSync(path.join(kit, 'images', sprite+'.png'))));
  }
  const createLaunchZip = vm.runInNewContext(zipSource.replace('export default function', 'function')+'\ncreateLaunchZip;', {console});
  const host = fakeHost();
  let api;
  const context = { GameGlobal: {}, document: {}, canvas: {}, wx: host, config,
    launchHost: launch, createLaunchZip, checkVersion: () => false,
    requirePlugin(name, args) {
      assert.equal(name, 'WXGameKit');
      api = args.customEnv.wx;
      return { default: { loadConfig(c) { assert.equal(c, config); } } };
    }
  };
  vm.runInNewContext(entry.replace(/^import .*$/gm, ''), context);
  assert(api && api !== host);
  let inflight = 0, peak = 0, interrupted = false;
  const offsets = [];
  const begin = Date.now();
  host.request = o => {
    const [, start, end] = o.header.Range.match(/^bytes=(\d+)-(\d+)$/).map(Number);
    assert.equal(o.url, remote);
    offsets.push(start);
    if (!interrupted && start === probe + 2 * block) {
      interrupted = true;
      host.hide();
      queueMicrotask(() => o.fail({ errMsg: 'request:fail interrupted' }));
      setTimeout(() => host.show(), 700);
      return { abort() {} };
    }
    inflight++; peak = Math.max(peak, inflight);
    if (!live) {
      queueMicrotask(() => {
        inflight--;
        o.success({ statusCode: 206, data: file.subarray(start, end + 1) });
      });
      return { abort() {} };
    }
    const request = https.get(o.url, { headers: o.header, timeout: o.timeout }, res => {
      const parts = [];
      res.on('data', part => parts.push(part));
      res.on('end', () => {
        inflight--;
        o.success({ data: Buffer.concat(parts), header: res.headers, statusCode: res.statusCode });
      });
      res.on('aborted', () => { inflight--; o.fail({ errMsg: 'connection interrupted' }); });
    });
    request.on('timeout', () => request.destroy(new Error('timeout')));
    request.on('error', e => { inflight--; o.fail({ errMsg: 'network ' + e.message }); });
    return { abort() { request.destroy(); } };
  };
  const run = start(api, { url: remote, filePath: undefined });
  const timer = setTimeout(() => { throw new Error('CDN check stalled'); }, 360000);
  const result = await run.result;
  clearTimeout(timer);
  assert.equal(host.calls.length, 0, 'unexpected native fallback');
  assert(interrupted && peak <= 3 && offsets.filter(n => n === 0).length === 1);
  assert(result.tempFilePath);
  assert.equal(run.progress.at(-1), 100);
  assert.deepEqual(run.events, ['ok', 'complete']);
  const actual = Buffer.concat(host.files.get(result.tempFilePath));
  host.files.delete(result.tempFilePath);
  host.cleaned();
  assert(actual.equals(file), 'Bytes do not match');
  const downloaded = Date.now();
  const raw = zlib.brotliDecompressSync(actual);
  assert.equal(raw.length, config.launch.data.fileSize);
  assert(raw.equals(fs.readFileSync(path.join(output, 'webgl/Build/webgl.data'))));
  console.log('transfer and integrity ms', downloaded - begin, 'inflate and compare ms', Date.now() - downloaded);
  console.log('PASS', live ? 'live CDN' : 'export', name, actual.length, '=>', raw.length,
    'MD5', digest(actual), 'parts', new Set(offsets).size, 'attempts', offsets.length,
    'maxConcurrent', peak, 'elapsed', (Date.now() - begin) / 1000);
}
if (process.argv.includes('--cdn') || process.argv.includes('--export')) await checkExport(process.argv.includes('--cdn'));
