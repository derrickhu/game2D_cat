const $=sel=>document.querySelector(sel);
const app=$('#app'),layer=$('#layer');
let page='home',flip=0,overlay='',noticeId,selectedTheme,active=[],playing=false,last;
function icon(key,w='',cls=''){
  const sheet=typeof key==='number', [W,H]=sheet?[1145,1374]:[1254,1254];
  const [x,y,a,b]=(sheet?secondSheet[key]:firstSheet[key])||[0,0,100,100];
  const crop=`width:${100*a/Math.max(a,b)}%;aspect-ratio:${a}/${b};background-position:${100*x/(W-a)}% ${100*y/(H-b)}%;background-size:${100*W/a}% ${100*H/b}%`;
  return `<span class="icon ${cls}" aria-hidden="true" ${w?`style="width:${w}rem"`:''}>${key==='cash'?'<i class="cash"></i>':`<i class="${sheet?'b':'a'}" style="${crop}"></i>`}</span>`;
}
const piece=(id,w)=>`<div class="piece g${grade(id)}" style="width:${w}rem">${icon('chip')}${icon(skins[id])}</div>`;
const btn=(a,cl,t,off=false)=>`<button data-do="${a}" class="${cl}" ${off?'disabled':''}>${t}</button>`;
const gel=(a,cl,t,off)=>btn(a,'gel '+cl,t,off);
const doneCount=(start,n)=>ids(start,n).filter(full).length;
const pending=()=>ids(0,37).filter(x=>full(x)&&!s.made.includes(x));
const money=(n,kind='cash')=>`<span class="price">${icon(kind,21)}${n}</span>`;
const tabs=(t)=>`<div class="tabs">${titles.map((name,i)=>btn('theme'+i,i===t?'gel rose':'bar',name)).join('')}</div>`;
const glints=(n=12)=>ids(0,n).map(i=>`<i class="spark" style="left:${(i*37+27)%94}%;top:${(i*19+3)%75+10}%;animation-delay:-${i*173}ms"></i>`).join('');
const header=()=>`<div class="head">${gel('back','blue back','返回')}${btn('help','bar',icon('cash',33)+s.money)}${btn('shop','bar',icon('ticket',34)+s.tickets)}${gel('help','blue info','?')}</div>`;
function showNotice(msg){
  clearTimeout(noticeId);$('#notice').textContent=msg;
  noticeId=setTimeout(()=>$('#notice').textContent='',1500);
}
function home(){
  return `<div class="home whole">${btn('stage','bar',icon('cash',29)+s.money)}
  ${btn('stage','entry',icon('machine')+'<span class="gel rose">扭蛋</span>')}</div>`;
}
function stage(){
  const g=12*s.theme;
  const starter=s.turn<10?`${icon('starter',32)}草莓奶油 · 再抽 <strong>${10-s.turn}</strong> 次集齐`:
    (pending().length?`<img width="8%" src="ui/lobby_workshop.png">工坊有 <strong>${pending().length}</strong> 张图纸待制作 ›`:
    `已集齐 ${doneCount(0,36)} / 36 · 查看背包 ›`);
  return `<div class="stage whole"><div class="rays"></div>${glints()}${header()}${tabs(s.theme)}
    <div class="podium"></div><div class="machine">${icon('machine')}</div>
    <button aria-label="查看奖池" data-do="bag" class="machinehit"></button>
    ${btn('bag','side bag',icon('bag')+'<span>背包</span>')}${btn('shop','side shop',icon('shop')+'<span>兑换</span>')}
    <div class="prizes"><div class="ribbon">本期精选</div>
    <div class="preview">${[1,3,11].map(i=>btn('detail'+(g+i),'center',piece(g+i,66))).join('')}
    ${btn('bag','all',`<b>${doneCount(g,12)}/12</b>全部款式 ›`)}</div>
    ${btn(s.turn<10?'detail36':pending().length?'work':'bag','gift',starter)}</div>
    <div class="bottom">${complete()?gel('switch','lime ten',doneCount(0,36)===36?'全部集齐 · 去工坊':'已集齐 · 换个主题'):
     gel('one','blue single','抽一次'+money(12))+gel('ten','lime ten','抽十次'+money(120))}</div>
    <p class="foot">${complete()?'本主题已集齐':`再抽 ${10-s.turn%10} 次必得稀有或典藏碎片 ×8`}</p></div>`;
}
const meter=id=>`<div class="meter"><i style="width:${100*s.qty[id]/need(id)}%"></i><span>${s.qty[id]} / ${need(id)}</span></div>`;
function bag(){
  const g=selectedTheme*12, left=ids(g,12).filter(i=>!full(i));
  left.sort((a,b)=>(s.qty[b]>0)-(s.qty[a]>0)||need(a)-s.qty[a]-need(b)+s.qty[b]||a-b);
  return `<div class="catalog"><b>常驻图纸 <strong>${doneCount(0,36)}</strong> / 36</b>${gel('work','rose',`去工坊 ${pending().length}`)}</div>
    ${tabs(selectedTheme)}
    ${left.length?`<div class="grid">${left.map(i=>btn('detail'+i,'item',`${piece(i,68)}<span class="name">${names[i]}</span>${meter(i)}`)).join('')}</div>`:
      `<div class="empty">${icon('bag',110)}本主题图纸已集齐</div>`}
    <div class="more">${s.turn<10?btn('detail36','giftline',`${icon('starter',31)} 迎新 · 草莓奶油　${s.qty[36]} / 20 ›`):`<p class="hint">集齐自动合成，在工坊里制作</p>`}</div>`;
}
function shop(){
  const hideAd=!s.ad&&shelf(1).every(full);
  return `<div class="catalog">每日兑换 · 每款限 4 片${btn('next','bar demo','模拟次日')}</div>
    <div class="tabs">${btn('free',!flip?'gel rose':'bar','今日上架')}${btn('extra',flip?'gel rose':'bar',s.ad?'加开货架':hideAd?'已集齐':'刷新一组',hideAd)}</div>
    <div class="grid">${shelf(flip).map(i=>`<div class="item">${btn('detail'+i,'center',piece(i,76))}
      <span class="name">${names[i]}</span>${meter(i)}
      ${gel('buy'+i,'blue',full(i)?'已集齐':!left(i)?'已兑完':`${icon('ticket',24)}4 换 1`,!left(i))}
      <span class="stock">今日已兑 ${s.bought[i]}/4</span></div>`).join('')}</div>
    ${hideAd?'<p class="hint">下一组图纸已全部集齐</p>':s.ad?'<p class="hint">今日已刷新，原货架仍可兑换</p>':gel('extra','rose change','<img src="ui/ico_ad_play.png">看视频刷新一次')}
    <p class="hint">第 ${s.day+1} 天 · 0 点换新</p>`;
}
function work(){
  return `<div class="catalog">扭蛋图纸 · 待制作 ${pending().length}${gel('bag','blue','碎片背包')}</div>
    ${pending().length?`<div class="grid ${pending().length===1?'solo':''}">${pending().map(i=>`<div class="item">
    ${icon(skins[i],92,'shine')}<span>${names[i]}</span>${gel('craft'+i,'lime','制作')}</div>`).join('')}</div>`:
    `<div class="empty"><img style="width:108rem" src="ui/lobby_workshop.png">${s.made.length?'已制作的款式已放入装扮':'集齐碎片后，图纸会放到这里'}</div>`}
    <div class="more">${gel('stage','rose','回到扭蛋机')}</div>`;
}
function render(to=page){
  if(to==='bag'&&page!=='bag')selectedTheme=s.theme;
  if(to==='shop'&&page!=='shop')flip=0;
  page=to;
  layer.innerHTML='';overlay='';$('#notice').textContent='';
  if(to==='home')app.innerHTML=home();
  else if(to==='stage')app.innerHTML=stage();
  else app.innerHTML=header()+`<section class="sheet subpage"><h2 class="ribbon">${({bag:'碎片背包',shop:'兑换小铺',work:'图纸工坊'})[to]}</h2>${({bag,shop,work})[to]()}</section>`;
}
const modal=(title,text)=>{
  overlay='modal';layer.innerHTML=`<div class="dim"><section class="sheet"><h2 class="ribbon">${title}</h2><button data-do="close" aria-label="关闭" class="close"></button>${text}</section></div>`;
};
function details(i){
  const days=(Math.floor(i/6)-s.day%6+6)%6;
  const canBuy=days===0||(days===1&&s.ad);
  modal(names[i],`<div class="item detail">${piece(i,127)}${tier[grade(i)]} · ${i===36?'迎新限定':titles[Math.floor(i/12)]}${meter(i)}
    <p>${i===36?'第 1、5、10 抽额外获得 4、6、10 片':`还差 ${need(i)-s.qty[i]} 片　·　${full(i)?"图纸已合成":canBuy&&!left(i)?"今天已兑完":canBuy?'今日可兑换':days===1?'明日上架':days+' 天后上架'}`}</p>
    ${full(i)?gel('work','rose','查看工坊'):i===36?gel('stage','lime','继续收集'):gel('goto'+i,'lime','去本主题抽取')+gel('offer'+i,'blue','查看兑换')}</div>`);
}
function help(){
  modal('扭蛋说明',`<div class="explain">
    <h3>选一个喜欢的主题</h3>每个主题有 8 双鞋和 4 款翅膀，同档内各款等概率。三个主题共用抽数。
    ${[0,3,11].map((id,i)=>`<div class="legend">${piece(id,36)}${tier[i]}　${[6,4,2][i]} 款　${[68,25,7][i]}%　集齐 ${need(id)} 片</div>`).join('')}
    普通抽取一次获得 3、5、8 片，概率依次为 60%、30%、10%。每累计第 10 抽固定 8 片，稀有 80%，典藏 20%。
    <h3>集齐后自动送到工坊</h3>首轮累计 1、5、10 抽另送迎新鞋 4、6、10 片。每抽送 1 张蝴蝶结券，每片多余碎片再换 1 张。4 张券换 1 片。集齐本主题自动停抽，只扣实际抽数。
    <h3>离线演示</h3>使用样例余额与固定随机种子。模拟广告和制作，刷新页面重置。<div class="actions">${gel('next','blue','模拟次日')}${gel('reset','rose','重置演示')}</div></div>`);
}
const timers=[];
function sound(key,delay=0,rate=1,volume=.28){
  const audio=$('#'+key+'FX');
  const fire=()=>{
    audio.volume=volume;audio.playbackRate=rate;audio.preservesPitch=false;audio.currentTime=0;
    audio.play().catch(()=>{});
  };
  if(delay)timers.push(setTimeout(fire,delay));else fire();
}
function animate(node,frames,start,duration){
  const anim=node.animate(frames,{duration,delay:start,fill:'both',easing:'linear'});
  active.push(anim);return anim;
}
function stop(){
  if(!playing)return;
  active.forEach(a=>a.finish());playing=false;
  timers.splice(0).forEach(clearTimeout);
  layer.querySelector('.skip')?.remove();
  app.innerHTML=stage();
}
function result(batch){
  last=batch;overlay='result';active=[];playing=true;
  const {cards,blueprints,bonus,refund}=batch, count=cards.length;
  const single=count===1, paid=refund+count;
  const highlight=cards.reduce((best,c,i)=>grade(c.id)>=grade(cards[best].id)?i:best,0);
  const hero=cards[highlight].id, feature=!single&&grade(hero)>0;
  layer.innerHTML=`<div class="whole drawlayer">
    <div class="whole veil"></div>
    <div class="rays"></div><div class="whole sparkles">${glints(28)}</div>
    <div class="rtitle">
      <div class="headline">${single?names[hero]:count===10?'十连收获':'本期集齐'}</div>
      <p>${single?tier[grade(hero)]+'图纸碎片':`共获得 ${cards.reduce((sum,x)=>sum+x.num,0)} 片${refund?' · 含重复 '+refund+' 片':''}`}</p>
    </div>
    <div class="flystrip ${single?'singlecard':''}">${feature?'<div class="focus"></div><div class="special">'+tier[grade(hero)]+' · '+names[hero]+'</div>':''}${cards.map((c,i)=>`<div class="drop ${i===highlight?'hero':''}">
    <div class="aura"></div>${piece(c.id,single?145:66)}
    <span class="num">×${c.num}</span>
    ${c.extra?`<small>${icon('ticket',13)}+${c.extra}</small>`:''}
    </div>`).join('')}</div>
    <div class="total">${icon('ticket',38)}+${paid}<span>${refund?`含多余碎片返还 ${refund}`:'抽取返还'}</span></div>
    <div class="resultinfo">
    ${blueprints.length?btn('work','earned',`${icon(skins[blueprints[0]],54)}<span>${blueprints.length===1?names[blueprints[0]]+'图纸':blueprints.length+' 张新图纸'}<br><b>已送入工坊 ›</b></span>`):bonus?
      btn('detail36','earned',`${icon('starter',52)}<span>迎新赠送 ×${bonus}<br><b>草莓奶油　${s.qty[36]} / 20</b></span>`):
      btn('bag','earned',`${icon(skins[hero],48)}<span>${names[hero]}<br><b>${s.qty[hero]} / ${need(hero)}　查看背包 ›</b></span>`)}
    </div>
    <div class="resultcta">${gel('stage','blue','完成')}${complete()?gel('switch','lime',doneCount(0,36)===36?'去工坊':'切换主题'):gel(single?'one':'ten','lime',`再抽${single?'一次':'十次'} ${money(single?12:120)}`)}</div>
    ${btn('bag','goBag','查看碎片背包 ›')}
    <button class="skip" data-do="skip" aria-label="跳过演出"><span>轻触跳过</span></button></div>`;
  const machine=$('.machine');
  animate(machine,[{transform:'translateY(0)'},{transform:'translateY(3%) rotate(-4deg)',offset:.18},{transform:'translateY(-5%) rotate(4deg)',offset:.42},{transform:'translateY(1%) rotate(-2deg)',offset:.61},{transform:'translateY(-1%) rotate(1deg)',offset:.84},{transform:'none'}],0,490);
  animate($('.veil'),[{opacity:0},{opacity:1}],270,300);
  animate($('.drawlayer .rays'),[{opacity:0},{opacity:.77},{opacity:.32}],350,900);
  animate($('.sparkles'),[{opacity:0},{opacity:1}],370,380);
  const pop=[{opacity:0,transform:'translateY(13rem) scale(.76)'},{opacity:1,transform:'translateY(-3rem) scale(1.05)',offset:.7},{opacity:1,transform:'none'}];
  animate($('.rtitle'),pop,395,365);
  const r=$('.machine').getBoundingClientRect(),unit=$('#screen').clientWidth/390;
  const order=[2,1,3,0,4,7,6,8,5,9].filter(i=>i<count&&i!==highlight).concat(highlight);
  let end=0;
  for(const [i,node] of [...layer.querySelectorAll('.drop')].entries()){
    const j=order.indexOf(i), rect=node.getBoundingClientRect(),star=i===highlight;
    const dx=(r.left+r.width*.5-rect.left-rect.width/2)/unit,dy=(r.top+.9*r.height-rect.top-rect.height/2)/unit;
    const spot=star&&feature;
    const t=335+j*92+(spot?195:0), duration=spot?990:star?605:485;
    const origin=`translate(${dx}rem,${dy}rem)`;
    const mid=`translate(${dx*.45}rem,${dy*.4-58}rem)`;
    if(spot){
      const panel=$('#screen').getBoundingClientRect();
      const across=(panel.left+panel.width*.5-rect.left-rect.width*.5)/unit;
      const up=(panel.top+panel.height*.43-rect.top-rect.height*.5)/unit;
      const center=`translate(${across}rem,${up}rem)`;
      animate($('.focus'),[{opacity:0},{opacity:1,offset:.21},{opacity:1,offset:.73},{opacity:0}],t,835);
      animate($('.special'),[{opacity:0,transform:'translateY(14rem)'},{opacity:1,transform:'none',offset:.24},{opacity:1,offset:.76},{opacity:0,transform:'translateY(-9rem)'}],t+100,680);
      animate(node,[
        {opacity:0,transform:`${origin} rotate(-20deg) scale(.1)`},
        {opacity:1,transform:`${center} rotate(-7deg) scale(2.6)`,offset:.24},
        {opacity:1,transform:`${center} rotate(3deg) scale(2.39)`,offset:.35},
        {opacity:1,transform:`${center} rotate(0deg) scale(2.46)`,offset:.64,easing:'cubic-bezier(.54,0,.24,1)'},
        {opacity:1,transform:'translate(0,2rem) rotate(2deg) scale(.92)',offset:.91},
        {opacity:1,transform:'none'}],t,duration);
    }else animate(node,[
      {opacity:0,transform:`${origin} rotate(-24deg) scale(.04)`},
      {opacity:1,transform:`${origin} rotate(-15deg) scale(.34)`,offset:.14},
      {opacity:1,transform:`${mid} rotate(${dx*.09}deg) scale(.81)`,offset:.43},
      {opacity:1,transform:`translate(0,2rem) rotate(3deg) scale(${star?1.19:1.1})`,offset:.72},
      {opacity:1,transform:'translate(0,-2rem) rotate(-1deg) scale(.97)',offset:.9},
      {opacity:1,transform:'none'}],t,duration);
    animate(node.querySelector('.num'),pop,t+duration*.66,195);
    animate(node.querySelector('.aura'),[{opacity:0,scale:.4},{opacity:star?1:.65,scale:1.25,offset:.35},{opacity:star?.55:.04,scale:1}],t+duration*(spot?.03:.38),spot?925:490);
    end=Math.max(end,t+duration);
  }
  animate($('.total'),pop,end-120,240);
  animate($('.resultinfo'),pop,end+30,285);
  animate($('.resultcta'),pop,end+185,250);
  const finish=animate($('.goBag'),[{opacity:0},{opacity:1}],end+215,230);
  finish.finished.then(()=>{if(active.includes(finish))stop()});
  sound('click');
  sound('open',325,1.1,.24);
  if(!single) [0,1,2,3,4].forEach(j=>sound('land',640+j*184,.92+j*.095,.15));
  sound('end',end-(feature?855:240),1.15,.24);
  if(matchMedia('(prefers-reduced-motion:reduce)').matches)stop();
}
function start(n){
  if(playing)return;
  if(complete()){showNotice('本主题已集齐');return}
  if(s.money<12*n){showNotice('余额不足，点右上角问号可重置演示');return}
  $('#endFX').pause();if(overlay)render('stage');
  const batch=draw(n);result(batch);
}
function act(a){
  if(playing){stop();return}
  if(a==='skip')return;
  if(a==='back')return render(page==='stage'?'home':'stage');
  if(a==='close')return render();
  if(a==='reset'){$('#endFX').pause();s=fresh();return render('home')}
  if(a==='switch'){
    const t=[0,1,2].find(t=>!complete(t));
    if(t==null)return render('work');
    s.theme=t;return render('stage');
  }
  if(['stage','bag','shop','work','home'].includes(a))return render(a);
  if(a==='help')return help();
  if(a==='next'){nextDay();flip=0;render();return showNotice('已模拟次日，货架已更新')}
  if(a==='one'||a==='ten')return start(a==='one'?1:10);
  if(a==='free'){flip=0;return render('shop')}
  if(a==='extra'){
    if(!s.ad&&shelf(1).every(full)){showNotice('下组图纸已全部集齐');return}
    if(!s.ad)return modal('刷新兑换',`<div class="item detail">${icon('shop',106)}<p>看完视频可加开 6 款，今天还能刷新 1 次</p>${gel('ad','lime','模拟看完视频')}${gel('close','blue','取消')}</div>`);
    flip=1;return render('shop');
  }
  if(a==='ad'&&!s.ad){s.ad=true;flip=1;return render('shop')}
  const match=a.match(/^([a-z]+)(\d+)$/);if(!match)return;
  const i=Number(match[2]);
  switch(match[1]){
    case 'theme':
      if(page==='bag')selectedTheme=i;else s.theme=i;
      return render();
    case 'detail':return details(i);
    case 'offer':render('shop');flip=s.ad&&shelf(1).includes(i)?1:0;return render();
    case 'goto':s.theme=Math.floor(i/12);return render('stage');
    case 'buy':{
      const ready=buy(i);if(!ready)return showNotice(s.tickets<4?'还差 '+(4-s.tickets)+' 张券':'今日已兑完');
      const pos=$('.grid').scrollTop;render();$('.grid').scrollTop=pos;
      if(ready.length)modal('图纸已合成',`<div class="item detail">${icon(skins[i],115)}${names[i]} · 已送入工坊${gel('work','lime','去工坊')}</div>`);
      else showNotice(names[i]+'  +1');
      break;
    }
    case 'craft':
      if(!pending().includes(i))return;
      sound("end",0,1.1);s.made.push(i);render('work');showNotice('模拟制作完成 · 已放入装扮');break;
  }
}
document.addEventListener('click',e=>{
  const target=e.target.closest('button[data-do]');if(!target||target.disabled||e.detail>1&&['one','ten','ad','craft'].includes(target.dataset.do))return;
  act(target.dataset.do);
});
document.addEventListener('keydown',e=>{if(e.key==='Escape')act(playing?'skip':overlay?'close':'back')});
const q=new URLSearchParams(location.search);
render('home');
if(['stage','work','bag','shop'].includes(q.get('view')))act(q.get('view'));
if(q.get('view')==='ten'){render('stage');start(10)}
