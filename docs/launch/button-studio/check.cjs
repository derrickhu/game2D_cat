// 只运行同目录的样机逻辑，无需浏览器或游戏存档。
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const api=Function(fs.readFileSync(path.join(__dirname,'game.js'),'utf8')+
 '\nreturn {fresh,draw,grant,buy,shelf,nextDay,need,grade,full,ids,skins,names,get s(){return s},reset(seed){s=fresh(seed);return s}}')();
const {reset,draw,grant,buy,shelf,nextDay,need,grade,ids,skins,names}=api;
assert.equal(new Set(skins).size,37);
assert.equal(new Set(names).size,37);
for(let t=0;t<3;t++){
 const counts=[0,0,0];let wings=0;
 for(let i=t*12;i<(t+1)*12;i++){
   counts[grade(i)]++;
   if(skins[i]>=20||['teal','angel'].includes(skins[i]))wings++;
 }
 assert.deepEqual(counts,[6,4,2]);assert.equal(wings,4);
}
for(let seed=0;seed<1000;seed++){
 const state=reset(seed);
 const batch=draw(10);
 assert.equal(state.money,1080);assert.equal(batch.bonus,20);assert(api.full(36));
 assert(batch.cards[9].ten&&batch.cards[9].num===8&&grade(batch.cards[9].id)>0);
 const singles=reset(seed);
 const seq=ids(1,10).flatMap(()=>draw(1).cards);
 assert.deepEqual(seq,batch.cards);assert.deepEqual(singles,state);
}
let s=reset(909);
s.money=11;const before=JSON.stringify(s);
assert(!draw(1)&&!draw(10));assert.equal(JSON.stringify(s),before);
s=reset();
for(let n=0;n<9;n++)draw(1);
s.theme=2;
const tenth=draw(1).cards[0];assert(tenth.ten&&tenth.id>=24&&grade(tenth.id)>0);
s=reset();
s.qty[3]=29;const done=[];
assert.equal(grant(3,8,done),7);assert.equal(grant(3,3,done),3);
assert.equal(s.tickets,10);assert.deepEqual(done,[3]);
s.made.push(3);assert.equal(grant(3,5,done),5);assert.equal(s.tickets,15);assert.deepEqual(done,[3]);
s=reset();
ids(0,12).forEach(i=>s.qty[i]=need(i));
s.qty[7]--;const final=draw(10);
assert.equal(final.cards.length,1);assert.equal(s.money,1188);
assert.equal(s.tickets,3);assert(!draw(1));assert.deepEqual(final.blueprints,[7]);
s=reset();s.tickets=40;s.qty[0]=19;
assert.deepEqual(buy(0),[0]);assert(!buy(0));assert.equal(s.tickets,36);
for(let j=0;j<4;j++)assert(buy(2));assert(!buy(2));assert(!buy(8));
s.ad=true;assert(buy(8));assert(buy(4));const seen=new Set();
for(let d=0;d<6;d++){
 for(const id of shelf())seen.add(id);nextDay();
 assert.equal(s.ad,false);assert.equal(s.bought.reduce((a,b)=>a+b,0),0);
}
assert.equal(seen.size,36);
console.log('PASS · 37 款唯一图标，三池数量，1000 组单抽与十连一致，跨池保底、欠款拦截、重复和溢出、集齐停抽、商店限额及六天轮换。');
