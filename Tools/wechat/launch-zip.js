// WXGameKit owns the screen until LoadingPageReady. Paint the full cover and the
// moving zipper on that same WebGL canvas, never take a 2D context on the screen.
// The default page stays available until all four local textures can be drawn.
export default function createLaunchZip(wx, canvas, config) {
  const page = config.loadingPage;
  let target = 0, current = 0, phase = '正在打开衣橱';
  let downloaded = 0, compiled = 0, processed = false;
  let display, frame, stopped = false, hidden = false, active = false;
  const unsubscribe = [];

  // The download contributes 75 points. Compilation can finish before or after it.
  // The last ten points belong to loading the save and building the first scene.
  function update() {
    if (stopped) return;
    target = Math.max(target, (processed ? 84 : Math.floor(downloaded * 75)) + compiled);
    phase = processed ? '正在整理衣橱' : downloaded >= 1 ? '正在布置衣橱' : '正在收集裙装';
  }
  function onBytes(fraction) {
    if (stopped || !Number.isFinite(fraction)) return;
    downloaded = Math.max(downloaded, Math.min(1, fraction));
    update();
  }
  function stop() {
    if (stopped) return;
    stopped = true;
    active = false;
    const old = display;
    display = null;
    if (frame != null && typeof cancelAnimationFrame === 'function') cancelAnimationFrame(frame);
    for (const reset of unsubscribe.splice(0)) {
      try { reset(); } catch (e) { console.warn('[LaunchZip] unsubscribe', String(e)); }
    }
    if (old) {
      try { old.dispose(); } catch (e) { console.warn('[LaunchZip] release', String(e)); }
    }
  }
  function fail(e) {
    console.warn('[LaunchZip] draw unavailable', String(e));
    stop();
  }
  function start(kit) {
    const life = kit.lifeCycle;
    if (!life || !life.on || !life.event || life.event.CallMain == null || !page) return;
    const listen = (name, fn) => {
      const event = life.event[name];
      if (event == null) return;
      life.on(event, fn);
      if (life.off) unsubscribe.push(() => life.off(event, fn));
    };
    let ready = false, art, previous = 0;
    function paint(time) {
      frame = null;
      if (stopped || hidden || !display) return;
      try {
        const now = time || Date.now();
        const dt = Math.min(80, Math.max(0, now - previous));
        if (dt >= 32 || previous === 0) {
          previous = now;
          current = Math.min(target, current + Math.max(.4, (target - current) * dt / 88));
          display.draw(Math.floor(current), phase, now);
          if (!active) {
            active = true;
            // Hide the SDK painter only AFTER a complete frame. It otherwise redraws
            // the opaque stock fill and concatenated status on top of our zipper.
            const nativePage = kit.splash && kit.splash.loadingPage;
            if (nativePage && nativePage.hide) nativePage.hide();
            display.draw(Math.floor(current), phase, now);
            console.info('[LaunchZip] first frame', canvas.width, canvas.height);
          }
        }
        frame = requestAnimationFrame(paint);
      } catch (e) { fail(e); }
    }
    function begin() {
      if (stopped || !ready || !art || display) return;
      try {
        display = createDisplay(wx, canvas, config, art);
        frame = requestAnimationFrame(paint);
      } catch (e) { fail(e); }
    }
    function available() { ready = true; begin(); }
    function complete(e) { return e && (e.type === 2 || e.type === 'IntervalEnd'); }
    listen('LoadingPageReady', available);
    listen('LoadAsset', e => { available(); if (complete(e)) onBytes(1); });
    listen('ReadAsset', () => { available(); onBytes(1); });
    listen('InstantiateWasm', e => {
      if (complete(e)) { compiled = 6; update(); }
    });
    listen('ProcessedAsset', () => { processed = true; update(); });
    listen('CallMain', () => {
      // The real plugin sends CallMain twice, including when off() is absent.
      // Never paint on top of the first Unity frame, or throw into the loader.
      if (stopped) return;
      try { if (display && active && !hidden) display.draw(90, '正在整理衣橱', 0); }
      catch (e) { console.warn('[LaunchZip] handoff', String(e)); }
      finally { stop(); }
    });
    const hide = () => { hidden = true; };
    const show = () => {
      hidden = false;
      if (!stopped && display && frame == null) frame = requestAnimationFrame(paint);
    };
    if (wx.onHide && wx.offHide && wx.onShow && wx.offShow) {
      wx.onHide(hide); wx.onShow(show);
      unsubscribe.push(() => { wx.offHide(hide); wx.offShow(show); });
    }
    const base = 'wx-game-kit/images/';
    const images = [];
    const sources = [page.materialConfig.backgroundImage, base+'launch_teeth.png', base+'launch_zip.png',
      base+'launch_heart.png', base+'launch_bow.png'];
    let pending = sources.length;
    sources.forEach((path, index) => {
      const image = wx.createImage();
      images[index] = image;
      image.onload = () => { if (!--pending) { art = images; begin(); } };
      image.onerror = () => fail('missing '+path);
      image.src = path;
    });
  }
  return { onBytes, start(kit) { try { start(kit); } catch (e) { fail(e); } }, stop };
}

function createDisplay(wx, canvas, config, images) {
  const page = config.loadingPage;
  const bar = page.barConfig.style;
  const label = page.textConfig.style;
  const w = page.designWidth, h = page.designHeight;
  const cx = w/2, cy = h-bar.bottom-bar.height/2;
  const textY = h-label.bottom-label.height/2;
  // A small offscreen surface holds only the status and zipper. The 1080p cover
  // is decoded and uploaded once, not copied back to the CPU each frame.
  const hud = wx.createCanvas();
  const width = 496, height = 128;
  hud.width = width * 2; hud.height = height * 2;
  const ctx = hud.getContext('2d');
  if (!ctx) throw new Error('no offscreen canvas');
  ctx.scale(2,2);
  const cfg = config.runtime.contextConfig;
  const glx = wx.env && (wx.env.isSuppportEmscriptenGLX || wx.env.isSupportEmscriptenGLX);
  const type = (glx ? 'wxwebgl' : 'webgl') + (cfg.contextType === 2 ? '2' : '');
  const gl = canvas.getContext(type, cfg.contextAttributes);
  if (!gl) throw new Error('no game context');
  const program = gl.createProgram();
  const vertices = gl.createBuffer();
  const cover = gl.createTexture(), patch = gl.createTexture();
  const vao = gl.createVertexArray && gl.createVertexArray();
  function dispose() {
    if (vao) gl.deleteVertexArray(vao);
    gl.deleteTexture(cover); gl.deleteTexture(patch);
    gl.deleteBuffer(vertices); gl.deleteProgram(program);
    hud.width = hud.height = 1;
  }
  function shader(kind, src) {
    const s = gl.createShader(kind);
    gl.shaderSource(s, src); gl.compileShader(s);
    gl.attachShader(program, s); gl.deleteShader(s);
  }
  function texture(tex, image) {
    gl.bindTexture(gl.TEXTURE_2D, tex);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    if (image) gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, image);
  }
  let rect;
  try {
    shader(gl.VERTEX_SHADER, 'attribute vec2 p;uniform vec4 rect;varying vec2 uv;void main(){uv=p;gl_Position=vec4(rect.xy+p*rect.zw,0.,1.);}');
    shader(gl.FRAGMENT_SHADER, 'precision mediump float;uniform sampler2D tex;varying vec2 uv;void main(){gl_FragColor=texture2D(tex,uv);}');
    gl.bindAttribLocation(program, 0, 'p');
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(program));
    rect = gl.getUniformLocation(program, 'rect');
    gl.bindBuffer(gl.ARRAY_BUFFER, vertices);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0,0,0,1,1,0,1,1]), gl.STATIC_DRAW);
    gl.bindBuffer(gl.ARRAY_BUFFER, null);
    gl.activeTexture(gl.TEXTURE0);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
    texture(cover, images[0]);
    texture(patch, null);
    gl.bindTexture(gl.TEXTURE_2D, null);
  } catch (e) { dispose(); throw e; }

  function draw(percent, phase, time) {
    const y = 74, x = (width-bar.width)/2 + bar.width*percent/100;
    ctx.clearRect(0,0,width,height);
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
    ctx.fillStyle = label.color; ctx.font = 'bold 24px sans-serif';
    ctx.fillText(phase, width/2-42, y+textY-cy);
    ctx.fillStyle = '#A41F5B'; ctx.font = 'bold 28px sans-serif';
    ctx.fillText(percent+'%', width/2+84, y+textY-cy);
    if (percent > 0) {
      ctx.drawImage(images[1], 0,0,images[1].width*percent/100,images[1].height,
        (width-bar.width)/2,y-bar.height/2,bar.width*percent/100,bar.height);
    }
    ctx.drawImage(images[2],x-20,y-20,40,40);
    ctx.save(); ctx.translate(x,y); ctx.rotate(.145*Math.sin(time*.004));
    ctx.drawImage(images[3],-22,-6,44,54);
    ctx.restore();
    // The tape spans 496 design pixels. The bow sits at its left edge, above the whole zipper.
    ctx.drawImage(images[4],width/2-248,y-40,84,80);

    const sw = gl.drawingBufferWidth, sh = gl.drawingBufferHeight;
    const scale = Math.min(sh/h, sw/534);
    const sx = 2*scale/sw, sy = 2*scale/sh;
    function quad(tex, x0, y0, tw, th) {
      gl.uniform4f(rect,(x0-cx)*sx,(h/2-y0)*sy,tw*sx,-th*sy);
      gl.bindTexture(gl.TEXTURE_2D, tex);
      gl.drawArrays(gl.TRIANGLE_STRIP,0,4);
    }
    gl.bindFramebuffer(gl.FRAMEBUFFER,null);
    gl.viewport(0,0,sw,sh);
    gl.disable(gl.DEPTH_TEST); gl.disable(gl.CULL_FACE);
    gl.disable(gl.SCISSOR_TEST); gl.disable(gl.BLEND);
    gl.activeTexture(gl.TEXTURE0);
    gl.useProgram(program);
    if (vao) gl.bindVertexArray(vao);
    gl.bindBuffer(gl.ARRAY_BUFFER,vertices);
    gl.enableVertexAttribArray(0);
    gl.vertexAttribPointer(0,2,gl.FLOAT,false,0,0);
    gl.clearColor(.89,.92,1,1); gl.clear(gl.COLOR_BUFFER_BIT);
    quad(cover,0,0,w,h);
    gl.bindTexture(gl.TEXTURE_2D,patch);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,false);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,true);
    gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,hud);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);
    quad(patch,cx-width/2,cy-y,width,height);
    gl.disable(gl.BLEND);
    if (vao) gl.bindVertexArray(null);
    else gl.disableVertexAttribArray(0);
    gl.bindTexture(gl.TEXTURE_2D,null);
    gl.bindBuffer(gl.ARRAY_BUFFER,null);
    gl.useProgram(null);
  }
  return {draw, dispose};
}
