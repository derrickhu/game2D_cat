// 独立的设计样机。数值只在当前页面生效。
const firstSheet = {
  machine:[84,12,479,620], bag:[632,20,292,282], shop:[946,22,306,284],
  chip:[650,330,283,282], ticket:[941,357,307,242], starter:[7,642,283,282],
  blue:[328,644,286,277], daisy:[637,640,288,282], boot:[952,634,270,294],
  loafer:[18,955,284,285], moon:[317,941,286,288], teal:[612,955,310,267], angel:[928,978,326,232]
};
const secondSheet = [[26,14,202,231],[251,47,197,195],[448,43,223,199],[671,47,221,195],[892,34,220,211],[27,277,197,205],[253,272,191,210],[471,266,209,214],[692,281,204,196],[896,264,221,218],[34,497,192,208],[248,509,196,193],[444,509,226,190],[670,505,227,210],[918,510,203,192],[22,733,201,200],[250,715,196,225],[446,736,226,198],[696,715,200,226],[918,737,207,195],[9,983,211,144],[237,977,211,154],[448,980,227,145],[675,966,229,168],[918,977,218,157],[9,1177,217,164],[237,1179,220,158],[464,1178,212,161],[676,1178,221,157],[907,1178,230,163]];
const titles = ['甜心派对','人鱼海湾','月夜花园'];
const names = `薄荷奶盖 雏菊软糖 蜜糖小翅 绒绒兔 草莓花仙 樱桃慕斯 可可甜圈 芋泥雪靴 幸运蝶 玫瑰糖霜 柑橘小狐 甜心天使
小鸭雨靴 水手之歌 浪花贝翼 珍珠贝壳 白羽之约 人鱼公主 云朵跑鞋 蓝缎舞鞋 碧海蝶翼 海星果冻 冰晶之舞 水母幻光
小瓢虫 南瓜灯 枫火之翼 丹凤朝阳 樱花雨 月光宝石 松林学院 摘星夜靴 霜雪之翼 红星球鞋 绿野仙踪 织梦星河
草莓奶油`.split(/\s+/);
const skins = [1,'daisy',20,18,21,0,2,'boot',27,14,13,'angel',
  4,5,22,6,23,7,'blue',10,'teal',8,11,24,
  3,16,26,19,28,'moon','loafer',9,25,17,12,29,'starter'];
const grade = id=>[0,0,0,1,1,2][id%6], need=id=>[20,30,40][grade(id)];
const tier=['精巧','稀有','典藏'];
const ids=(start,n)=>Array.from({length:n},(_,i)=>start+i);
function fresh(seed=909) {
  return {money:1200,tickets:0,turn:0,theme:0,day:0,ad:false,seed,qty:Array(37).fill(0),bought:Array(36).fill(0),made:[]};
}
let s=fresh();
const full = id=>s.qty[id]>=need(id);
const complete = (t=s.theme)=>ids(12*t,12).every(full);
const rand = ()=>((s.seed=(Math.imul(s.seed,1664525)+1013904223)>>>0)/4294967296);
function grant(id,num,batch){
  const add=Math.min(num,need(id)-s.qty[id]);
  s.qty[id]+=add;
  if(add && full(id))batch.push(id);
  s.tickets+=num-add;
  return num-add;
}
function draw(n){
  if(![1,10].includes(n)||s.money<12*n||complete()) return;
  const result={cards:[],blueprints:[],bonus:0,refund:0};
  for(let i=0;i<n&&!complete();i++){
    s.money-=12;s.turn++;s.tickets++;
    const u=rand(),v=rand(),w=rand(),ten=s.turn%10===0;
    const g=ten?(u<.8?1:2):(u<.68?0:u<.93?1:2);
    const pool=ids(s.theme*12,12).filter(id=>grade(id)===g);
    const id=pool[Math.floor(v*pool.length)],num=ten?8:w<.6?3:w<.9?5:8;
    const extra=grant(id,num,result.blueprints);
    result.refund+=extra;result.cards.push({id,num,extra,ten});
    const bonus=({1:4,5:6,10:10})[s.turn]||0;
    if(bonus){grant(36,bonus,result.blueprints);result.bonus+=bonus}
  }
  return result;
}
const shelf=(page=0)=>ids(((s.day+page)%6)*6,6);
const left=id=>Math.min(need(id)-s.qty[id],4-s.bought[id]);
function buy(id){
  if((!shelf().includes(id)&&!(s.ad&&shelf(1).includes(id))) || s.tickets<4 || left(id)<=0)return;
  const done=[];s.tickets-=4;s.bought[id]++;grant(id,1,done);
  return done;
}
function nextDay(){s.day++;s.ad=false;s.bought.fill(0)}

