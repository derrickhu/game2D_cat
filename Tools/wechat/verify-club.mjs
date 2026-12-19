// Exercise the emitted bridge, with no network, WeChat account or real post.
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {runInNewContext} from 'node:vm';
import {join} from 'node:path';

const root = 'wechat-minigame/minigame';
const kit = join(root, 'wx-game-kit');
const dir = join(kit, 'wx-wasm-sdk');
const source = path => readFileSync(path, 'utf8');
assert.match(source(join(root, 'game.js')), /['"]\.\/wx-game-kit\/index['"]/);
assert.match(source(join(kit, 'index.js')), /['"]\.\/wx-wasm-sdk\/index['"]/);
const entry = source(join(dir, 'index.js'));
for (const name of ['sdk','gameClub']) assert.ok(entry.includes('...'+name));

let result, config, visible = false;
const context = {
  moduleHelper: {send(_, raw) { result = JSON.parse(JSON.parse(raw).res); }},
  wx: {
    createGameClubButton(opts) {
      config = opts;
      return {show() { visible = true; }, destroy() { visible = false; }};
    }
  }
};
// Only resolve the SDK's local modules and replace the native boundary.
function load(file, name) {
  const js = source(join(dir,file+'.js')).replace(/^import .*$/gm, '')
    .replace('export default {', 'const '+name+' = {')
    .replace(/^export (function|const) /gm, '$1 ');
  runInNewContext(js, context, {filename:file+'.js'});
}
load('resType');
load('resTypeOther');
load('utils');
load('sdk', 'sdk');
load('game-club', 'buttons');
const {sdk, buttons} = runInNewContext('({sdk, buttons})', context);
for (const direct of [false, true]) {
  function call(method, options, callback) {
    result = null;
    context.wx[method[0].toLowerCase()+method.slice(1)] = callback;
    const json = JSON.stringify(options);
    if (direct) sdk['WX_'+method](json, 'test');
    else sdk.WX_OneWayFunction(method, method+'SuccessCallbackResult',
      'GeneralCallbackResult','GeneralCallbackResult',json,'test');
    return result;
  }
  for (const method of ['GetSetting','OpenSetting']) {
    for (const value of [true,false,undefined]) {
      const auth = {'scope.userInfo':false};
      if (value !== undefined) auth['scope.gameClubData'] = value;
      const reply = call(method, {}, o => o.success({authSetting:{...auth}}));
      assert.deepEqual(reply.authSetting, auth, method+' must preserve scope state');
    }
  }
  const list = [{type:6,subKey:null},{type:6,subKey:''},{type:1,subKey:'keep'}];
  const data = call('GetGameClubData', {dataTypeList:list}, o => {
    assert.deepEqual(JSON.parse(JSON.stringify(o.dataTypeList)), [{type:6},{type:6},list[2]]);
    o.success({encryptedData:'test', iv:'iv'});
  });
  assert.equal(data.encryptedData,'test');
  assert.equal(data.iv, 'iv');
  for (const key of ['errno','errCode']) {
    const error = call('GetGameClubData', {}, o => o.fail({errMsg:'getGameClubData:fail',[key]:112}));
    assert.match(error.errMsg,/errno 112/);
  }
}
const style = {top:570,left:64,width:127,height:42,fontSize:12};
for (const openlink of ['', 'keep']) {
  const id = buttons.WXCreateGameClubButton(JSON.stringify({
    type:0, text:' ', styleRaw:JSON.stringify(style), openlink
  }));
  assert.equal(config.type,'text');
  assert.equal(config.openlink, openlink || undefined);
  assert.deepEqual(JSON.parse(JSON.stringify(config.style)), style);
  buttons.WXGameClubButtonShow(id);
  assert.ok(visible);
  buttons.WXGameClubButtonDestroy(id);
  assert.ok(!visible);
}
console.log('WXGameKit club bridge OK · both SDK paths · scopes, post payload, privacy error, native overlay');
