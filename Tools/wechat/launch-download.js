// WXGameKit receives this facade via customEnv. Never replace the application's wx.
// Confirm Range support and writable storage without serializing a 2 MiB
// download ahead of the other lanes. Keep the full-size window at 6 MiB.
const PROBE = 256 * 1024;
const BLOCK = 2 * 1024 * 1024;
const WINDOW = 3;
const RETRIES = [500, 1500, 3500];
const NATIVE_TIMEOUT = 300000;

export default function launchHost(wx, config, bytes, digest, onBytes) {
  const data = config.launch.data;
  const base = config.network.dataFileCDN.replace(/\/+$/, '');
  const prefix = (data.subPrefix || '').replace(/^\/+|\/+$/g, '');
  const key = [base, prefix, data.fileMD5 + '.data.bin'].filter(Boolean).join('/');
  if (data.loadFromSubpackage || !base || !data.fileMD5) return wx;

  function downloadFile(options) {
    const path = String(options.url || '').split(/[?#]/)[0];
    if ((path !== key && path !== key + '.br') ||
        Object.keys(options.header || {}).some(k => k.toLowerCase() === 'range')) {
      return wx.downloadFile(options);
    }
    return download(wx, options, bytes, digest, onBytes);
  }

  return Object.create(wx, { downloadFile: { value: downloadFile, enumerable: true } });
}

function download(wx, options, bytes, digest, onBytes) {
  const startedAt = Date.now();
  const fs = wx.getFileSystemManager();
  const dest = options.filePath;
  // WXGameKit 1.3.6 normally omits filePath and reads tempFilePath itself.
  const ranged = wx.env && wx.env.USER_DATA_PATH && (!dest || dest.startsWith(wx.env.USER_DATA_PATH + '/')) &&
    wx.request && fs.writeFile && fs.appendFile && fs.rename && fs.getFileInfo && fs.unlink;
  // A single staging path also reclaims an incomplete write from an older build.
  const part = ranged && wx.env.USER_DATA_PATH + '/dresssort-launch.partial';
  const kit = typeof GameGlobal !== 'undefined' && GameGlobal.WXGameKit;
  const progress = new Set();
  const headers = new Set();
  const tasks = new Set();
  const ready = new Map();
  const timers = new Set();
  let hidden = false, done = false, native = !ranged, writing = false, verifiedHeaders = true;
  let committed = 0, next = 0, reported = 0, reclaimed = false;
  const pending = new Set();
  const canPause = wx.onShow && wx.offShow && wx.onHide && wx.offHide;
  const onHide = () => { hidden = true; };
  const onShow = () => {
    hidden = false;
    const work = Array.from(pending);
    pending.clear();
    work.forEach(fn => fn());
  };
  if (canPause) {
    wx.onHide(onHide);
    wx.onShow(onShow);
  }

  function stopRequests() {
    pending.clear();
    timers.forEach(timer => clearTimeout(timer));
    timers.clear();
    ready.clear();
    tasks.forEach(task => task.abort());
    tasks.clear();
  }
  function cleanup() {
    if (ranged && !writing) fs.unlink({ filePath: part, fail() {} });
  }
  function releaseAfterRead() {
    // The compressed file is ours, not a permanent second copy of the kit cache.
    const life = kit && kit.lifeCycle;
    if (!life || !life.on || !life.event) return;
    const event = life.event.ProcessedAsset || life.event.CallMain;
    if (!event) return;
    let released = false;
    const release = () => {
      if (released) return;
      released = true;
      cleanup();
      if (life.off) life.off(event, release);
    };
    life.on(event, release);
  }
  function finish(ok, result) {
    if (done) return;
    done = true;
    stopRequests();
    if (canPause) {
      wx.offHide(onHide);
      wx.offShow(onShow);
    }
    if (!ok) cleanup();
    else console.info('[LaunchData] complete', native ? 'native' : 'range', Date.now() - startedAt, 'ms');
    const callback = ok ? options.success : options.fail;
    try { if (callback) callback(result); }
    finally { if (options.complete) options.complete(result); }
  }
  function later(fn, ms) {
    const timer = setTimeout(() => {
      timers.delete(timer);
      if (done) return;
      if (hidden) pending.add(fn);
      else fn();
    }, ms);
    timers.add(timer);
  }
  function report(n, total) {
    if (!total || n <= reported || done) return;
    reported = n;
    if (onBytes) onBytes(Math.min(1, n / total));
    progress.forEach(cb => cb({ progress: Math.min(100, Math.floor(100 * n / total)),
      totalBytesWritten: n, totalBytesExpectedToWrite: total }));
  }
  function retry(error, attempt, fn) {
    const message = String(error.errMsg || error.message || error);
    if (attempt >= RETRIES.length || !/interrupt|time[ -]?out|network|connection|socket|reset|offline|dns|timed out/i.test(message)) {
      return false;
    }
    console.warn('[LaunchData] retry', attempt + 1, 'foreground', !hidden, 'saved', committed);
    later(fn, RETRIES[attempt]);
    return true;
  }
  function original(attempt) {
    if (done) return;
    let task;
    const fail = error => {
      tasks.delete(task);
      if (!done && !retry(error, attempt, () => original(attempt + 1))) finish(false, error);
    };
    try {
      task = wx.downloadFile(Object.assign({}, options, {
        timeout: Math.max(options.timeout || 0, NATIVE_TIMEOUT),
        complete: undefined, fail,
        success(result) {
          tasks.delete(task);
          if (result.statusCode === 200) report(bytes, bytes);
          finish(true, result);
        }
      }));
      if (done || !task) return;
      tasks.add(task);
      if (task.onProgressUpdate) task.onProgressUpdate(e => report(e.totalBytesWritten, e.totalBytesExpectedToWrite));
      if (task.onHeadersReceived) task.onHeadersReceived(e => headers.forEach(cb => cb(e)));
    } catch (error) { fail(error); }
  }
  // Do not change host/network configuration to make Range work. If unsupported
  // or out of disk space, hand off the original URL and destination to downloadFile.
  function fallback(reason) {
    if (native || done) return;
    native = true;
    console.warn('[LaunchData] using native download', reason);
    stopRequests();
    cleanup();
    later(() => original(0), 0);
  }
  function promote() {
    fs.getFileInfo({ filePath: part, digestAlgorithm: 'md5',
      fail: () => fallback('file check'),
      success(info) {
        if (done || native) return;
        // Some FS versions only return size. In that case require every range
        // and its COS object ETag to have matched the compressed build.
        const checked = info.digest ? String(info.digest).toLowerCase() === digest : verifiedHeaders;
        if (info.size !== bytes || !checked) return fallback('digest');
        if (!dest) {
          releaseAfterRead();
          report(bytes, bytes);
          finish(true, { statusCode: 200, tempFilePath: part, errMsg: 'downloadFile:ok' });
          return;
        }
        writing = true;
        fs.rename({ oldPath: part, newPath: dest,
          fail() { writing = false; fallback('rename'); },
          success() {
            writing = false;
            report(bytes, bytes);
            finish(true, { statusCode: 200, filePath: dest, errMsg: 'downloadFile:ok' });
          }
        });
      }
    });
  }
  function drain() {
    if (done || native || writing || !ready.has(committed)) return;
    const data = ready.get(committed);
    ready.delete(committed);
    writing = true;
    fs[committed ? 'appendFile' : 'writeFile']({ filePath: part, data,
      fail(err) {
        writing = false;
        console.warn('[LaunchData] staging failed at', committed, err && err.errMsg);
        const cache = kit && kit.fs;
        if (!done && !native && !reclaimed && cache && cache.cleanCache &&
            /storage limit|quota|space|disk full/i.test(err && err.errMsg)) {
          // Ask the kit to evict only its disposable asset cache, once. PlayerPrefs
          // and the application's own storage are never enumerated or cleared.
          reclaimed = true;
          const watchdog = setTimeout(() => fallback('cache timeout'), 4000);
          timers.add(watchdog);
          Promise.resolve().then(() => cache.cleanCache(bytes - committed)).then(res => {
            clearTimeout(watchdog);
            timers.delete(watchdog);
            if (done || native) return;
            if (res && res.exceedMax) return fallback('quota');
            ready.set(committed, data);
            later(drain, 0);
          }).catch(() => fallback('quota'));
          return;
        }
        fallback('write');
      },
      success() {
        writing = false;
        if (done || native) return cleanup();
        committed += data.byteLength;
        if (committed === bytes) return promote();
        report(committed, bytes);
        pump();
        drain();
      }
    });
  }
  function fetchBlock(start, attempt) {
    if (native || done) return;
    if (hidden) return pending.add(() => fetchBlock(start, attempt));
    const end = Math.min(start === 0 ? PROBE : start + BLOCK, bytes) - 1;
    let task;
    const fail = error => {
      tasks.delete(task);
      if (native || done) return;
      if (!retry(error, attempt, () => fetchBlock(start, attempt + 1))) fallback('range request');
    };
    try {
      task = wx.request({ url: options.url, method: 'GET', responseType: 'arraybuffer',
        header: Object.assign({}, options.header, { Range: 'bytes=' + start + '-' + end }),
        timeout: 45000, fail,
        success(res) {
          tasks.delete(task);
          if (native || done) return;
          const h = res.header || {};
          const range = h['Content-Range'] || h['content-range'];
          const etag = String(h.ETag || h.Etag || h.etag || '').replace(/"/g, '').toLowerCase();
          if (!range || etag !== digest) verifiedHeaders = false;
          if (res.statusCode !== 206 || !res.data || res.data.byteLength !== end - start + 1 ||
              (range && range !== 'bytes ' + start + '-' + end + '/' + bytes)) return fallback('unsupported range');
          if (start === 0) headers.forEach(cb => cb({ header: { 'Content-Length': String(bytes) } }));
          ready.set(start, res.data);
          drain();
        }
      });
      if (task && !native && !done) tasks.add(task);
    } catch (error) { fail(error); }
  }
  function pump() {
    // Probe once, then keep at most three blocks in flight or awaiting disk.
    const limit = committed ? committed + WINDOW * BLOCK : PROBE;
    while (!native && !done && next < Math.min(limit, bytes)) {
      const start = next;
      next += start === 0 ? PROBE : BLOCK;
      fetchBlock(start, 0);
    }
  }

  console.info('[LaunchData]', native ? 'native' : 'range', bytes, dest ? 'file' : 'temp');
  if (native) original(0);
  else pump();
  return {
    abort() { finish(false, { errMsg: 'downloadFile:fail abort' }); },
    onProgressUpdate(fn) { progress.add(fn); },
    offProgressUpdate(fn) { if (fn) progress.delete(fn); else progress.clear(); },
    onHeadersReceived(fn) { headers.add(fn); },
    offHeadersReceived(fn) { if (fn) headers.delete(fn); else headers.clear(); }
  };
}
