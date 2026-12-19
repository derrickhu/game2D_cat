// Tests the local export independently of (and never in place of) the platform upload gate.
import assert from 'node:assert/strict'
import {readFileSync as read, readdirSync as list, statSync} from 'node:fs'
import {brotliDecompressSync} from 'node:zlib'
import vm from 'node:vm'
import {fileURLToPath} from 'node:url'

const root = fileURLToPath(new URL('../', import.meta.url))
const dir = root + 'douyin-minigame/tt-minigame/'
const get = name => read(dir + name,'utf8')
const config = JSON.parse(get('game.json'))
const project = JSON.parse(get('project.config.json'))
const cs = read(root+'Assets/DressSort/Scripts/Platform/DouyinConfig.cs','utf8')
assert.equal(project.appid,cs.match(/string AppId = "([^"]*)"/)[1])
assert.ok(!project.appid || /^tt[a-z0-9]+$/i.test(project.appid))
assert.equal(config.usePrivacyCheck,true)
assert.ok(config.plugins.UnityPlugin.version)
assert.deepEqual(config.subpackages.map(p=>p.name).sort(),['data-package','wasmcode'])
assert.deepEqual(list(dir+'data-package'),['game.js'])
assert.doesNotMatch(get('unity-namespace.js'),/player-connection-ip/)
const framework = get('webgl.framework.js')
assert.match(framework,/\bvar DouyinHost\b/)
assert.match(get('unity-namespace.js'),/dataFileSubPrefix:\s*['"]['"]/)
for (const token of ['setImRankData','getImRankList','getGameRecorderManager','addShortcut','checkScene',
  'getMenuButtonBoundingClientRect','showShareMenu','createRewardedVideoAd','checkShortcut','createInnerAudioContext'])
  assert.ok(framework.includes(token),'Missing host API in compiled player: '+token)
const modals = []
const global = {}
let now = 5000, starts = 0, adds = 0, shares = [], videos = [], ads = [], anonymous = false
const events = [], listeners = {}
const last = type => events.filter(x=>x.type===type).at(-1)
const tt = {
  getSystemInfoSync:()=>({platform:'ios',screenWidth:393,screenHeight:852,pixelRatio:3,safeArea:{top:59,bottom:818}}),
  getMenuButtonBoundingClientRect:()=>({bottom:91}),
  createCanvas:()=>({}),
  setImRankData:o=>listeners.submitted=o,
  getImRankList:o=>listeners.rank=o,
  onShareAppMessage:f=>listeners.card=f,
  login:o=>o.success(anonymous ? {anonymousCode:'guest'} : {code:'test'}),
  checkScene:o=>o.success({isExist:o.scene==='sidebar'}),
  navigateToScene:o=>o.success(),
  checkShortcut:o=>o.success({status:{exist:adds>2}}),
  addShortcut:o=>{
    if (++adds===1) return o.fail({errNo:21500})
    if (adds===2) return o.fail({errMsg:'addShortcut:fail cancel'})
    o.success()
  },
  createInnerAudioContext:()=>({pause(){this.paused=true},play(){this.paused=false}}),
  getUserInfo:o=>o.success({userInfo:{nickName:'QA',avatarUrl:'https://example.invalid/a'}}),
  showModal:o=>{modals.push(o);o.success?.({confirm:true})},
  shareAppMessage:o=>{shares.push(o);o.success?.()},
  getGameRecorderManager:()=>({
    onStart:f=>listeners.start=f,onStop:f=>listeners.stop=f,
    start(){listeners.start()},stop(){listeners.stop({videoPath:'local.mp4'})},
    recordClip:o=>videos.push(o.timeRange)
  }),
  createRewardedVideoAd(o){
    const a = {o,onClose:f=>a.close=f,onError:f=>a.error=f,show:async()=>{},load:async()=>{}}
    ads.push(a)
    return a
  }
}
for (const e of ['onShow','onHide','onTouchStart','onTouchEnd','onTouchCancel']) tt[e]=f=>listeners[e]=f
global.tt=tt
vm.runInNewContext(get('game.js'),{
  tt,GameGlobal:global,window:global,globalThis:global,self:global,
  require:id=>id.includes('plugin-config') ? {launchEventType:{},scaleMode:{}} : {},
  requirePlugin:()=>class {onLaunchProgress(){} onModulePrepared(){} startGame(){starts++}}
})
assert.equal(starts,1)
const cfg = global.managerConfig
assert.equal(cfg.loadDataPackageFromSubpackage,true)
assert.equal(cfg.compressDataPackage,true)
assert.equal(list(dir+'wasmcode').filter(n=>n.endsWith('.wasm.br')&&n.startsWith(cfg.CODE_FILE_MD5)).length,1)
assert.equal(cfg.loadingPageConfig.iconConfig.visible,false)
assert.equal(cfg.loadingPageConfig.materialConfig.backgroundImage,'backgroundportrait.png')
assert.ok(statSync(dir+'backgroundportrait.png').size>10000)
tt.showModal({content:'wasm编译耗时: 80ms'})
tt.showModal({content:'网络异常'})
assert.equal(modals.length,1)
assert.equal(modals[0].content,'网络异常')
assert.match(cfg.DATA_CDN,/^https:\/\/[^/]+\/dresssort\/StreamingAssets\/$/)
assert.match(cfg.DATA_FILE_MD5,/^[0-9a-f]{16,32}$/)
const file = cfg.DATA_FILE_MD5+'.webgl.data.unityweb.bin.br'
const br = read(dir+'../webgl/'+file)
const data = brotliDecompressSync(br)
assert.equal(data.length,Number(cfg.DATA_FILE_SIZE))
assert.ok(data.equals(read(dir+'../webgl/Build/webgl.data')), 'First download differs from the exported game data')
assert.match(data.subarray(0,24).toString(),/^(?:Tuanjie|Unity)WebData1\.0\x00/)
console.log('PASS game.js plugin boot, modal, cover, data-package and first data',file,br.length,'=>',data.length)
const lib = {}
const context = {
  tt,GameGlobal:global,LibraryManager:{library:lib},mergeInto:Object.assign,autoAddDeps(){},
  Date:{now:()=>now},SendMessage:(obj,fn,msg)=>events.push(JSON.parse(msg)),
  UTF8ToString:x=>x,stringToUTF8:(s,p)=>p.value=s
}
vm.runInNewContext(read(root+'Assets/Plugins/DouyinBridge.jslib','utf8'),context)
context.DouyinHost=lib.$DouyinHost
const called = new Set()
const call = (name,...args)=>{called.add('Douyin_'+name);return lib['Douyin_'+name](...args)}
call('Init')
assert.equal(call('GetHost'),1)
assert.equal(call('IsDevtools'),0)
const out = {}
call('GetSafeArea',out,256)
assert.equal(out.value,'393,852,59,34,91,3')
call('Login')
assert.equal(last('login').ok,1)
anonymous=true
call('Login')
assert.equal(last('login').ok,0)
call('CheckSidebar')
assert.equal(last('sidebar_sup').ok,1)
call('NavigateSidebar')
const opts={scene:'021036',launch_from:'homepage',location:'sidebar_card'}
listeners.onShow(opts)
assert.equal(call('IsLaunchedFromSidebar'),1)
call('GetLaunchInfo',out,1024)
assert.equal(JSON.parse(out.value).scene,'021036')
for(const key in opts){
  listeners.onShow({...opts,[key]:'other'})
  assert.equal(call('IsLaunchedFromSidebar'),0)
}
call('AddShortcut')
assert.equal(last('shortcut_add').data,'gesture_retry')
listeners.onTouchEnd({})
assert.equal(adds,1)
call('ArmAddShortcut')
listeners.onTouchEnd({})
call('AddShortcut')
call('DisarmAddShortcut')
call('CheckShortcut')
assert.equal(adds,2)
assert.equal(last('shortcut_add').ok,0)
assert.equal(last('shortcut_state').ok,0)
now+=1000
call('ArmAddShortcut')
listeners.onTouchEnd({})
call('AddShortcut')
call('DisarmAddShortcut')
call('CheckShortcut')
assert.equal(adds,3)
assert.equal(last('shortcut_add').ok,1)
assert.equal(last('shortcut_state').ok,1)
call('ArmUserProfile')
listeners.onTouchEnd({})
call('DisarmUserProfile')
call('RequestUserProfile')
assert.equal(last('user_profile').ok,1)
call('AskOpenSetting','settings')
call('Vibrate',0)
call('SetClipboard','QA')
call('NavigateMiniProgram','', '')
call('SubmitRank',0)
assert.equal(listeners.submitted,undefined)
call('SubmitRank',17)
assert.equal(listeners.submitted.value,'17')
assert.equal(call('ShowRank'),1)
assert.equal(listeners.rank.zoneId,'dresssort_tt')
assert.equal(listeners.rank.zoneId,listeners.submitted.zoneId)
call('InstallShare','test','')
const shareFile = listeners.card().imageUrl
assert.ok(statSync(dir+shareFile).size>10000)
call('ShareAppMessage','test','')
assert.equal(shares.at(-1).imageUrl,shareFile)
call('MusicWarm','home','url')
call('MusicPlay','home','url',0.3)
call('MusicSetVolume',0.2)
call('MusicSetDuck',1)
call('MusicSetDuck',0)
assert.equal(call('MusicPlaying'),1)
listeners.onHide()
assert.equal(call('MusicPlaying'),0)
listeners.onShow({})
assert.equal(call('MusicPlaying'),1)
call('MusicStop')
assert.equal(call('MusicPlaying'),0)
console.log('PASS login, safe area, profile, sidebar, desktop gesture 21500, cancel and retry, audio lifecycle')
const tick=()=>new Promise(r=>setImmediate(r))
call('ShowRewardedAd','')
assert.equal(last('ad_error').ok,0)
for(const res of [undefined,{isEnded:false},{isEnded:true}]){
  call('ShowRewardedAd','a')
  await tick()
  assert.equal(ads.length,1)
  assert.deepEqual(Object.keys(ads[0].o),['adUnitId'])
  ads[0].close(res)
  assert.equal(last('ad_closed').ok,Number(res?.isEnded===true))
}
call('ShowRewardedAd','b')
await tick()
ads[0].close({isEnded:true})
ads[1].close({isEnded:false})
assert.equal(last('ad_closed').ok,0)
for(const duration of [2999,3000]){
  call('RecorderStart',120)
  call('RecorderClip',3,1)
  now+=duration
  call('RecorderStop')
  assert.equal(shares.filter(s=>s.channel==='video').length,0)
  call('RecorderShare','video','test')
}
assert.equal(videos.length,2)
assert.equal(shares.filter(s=>s.channel==='video').length,1)
assert.equal(shares.at(-1).extra.videoPath,'local.mp4')
call('Exit')
assert.deepEqual(Object.keys(lib).filter(k=>k.startsWith('Douyin_')&&!called.has(k)),[])
console.log('PASS rewarded ads, re-use, cancellation, recording boundary and share by click, all',called.size,'bridge functions invoked')
if(process.argv.includes('--cdn')){
  const response=await fetch(cfg.DATA_CDN+file,{signal:AbortSignal.timeout(90000)})
  assert.equal(response.status,200)
  assert.ok(br.equals(Buffer.from(await response.arrayBuffer())))
  console.log('PASS full CDN response byte-for-byte',br.length)
}
if(!project.appid)console.warn('LOCAL ONLY - no AppID, no platform receipt')

