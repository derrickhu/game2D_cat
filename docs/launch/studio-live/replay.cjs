// 离线模拟，和游戏存档/广告接口完全隔离。node docs/launch/studio-live/replay.cjs
const fs = require('node:fs'), path=require('node:path'), assert=require('node:assert/strict')
const rows=fs.readFileSync(path.join(__dirname,'../../balance/levels.csv'),'utf8').trim().split(/\r?\n/).slice(1)
const levels=rows.map(r=>Number(r.split(',')[2]))
assert.equal(levels.length,1000)
assert.equal(levels.reduce((a,b)=>a+b),6893)
const n=10000, maxDay=180, dailyCap=4
function simulate(size,pace,task,shop,mode='nearest',themes=3,material=.15,full=false){
 const groups=size/6, pool=size/themes, count=[pool/2,pool/3,pool/6], need=[20,30,40]
 assert.equal(pool%6,0)
 const goals=Array.from({length:size},(_,id)=>need[id%6<3?0:id%6<5?1:2])
 const income=[0]
 for(let d=1;d<=maxDay;d++)income[d]=income[d-1]+task+levels.slice((d-1)*pace,d*pace).reduce((a,b)=>a+b,0)
 const first=[],rare=[],top=[],all=[],spent=[],days=[7,14,30,60,90,120], ownedAt=days.map(()=>0)
 let token=20261219
 const rand=()=>((token=(Math.imul(token,1664525)+1013904223)>>>0)/4294967296)
 for(let r=0;r<n;r++){
   const bag=new Uint8Array(size),completed=new Uint8Array(themes)
   let chosen=0
   let pulls=0,owned=0,coupon=0,excess=0,bought=0,dropped=0,converted=0
   let a=181,b=181,c=181,end=181
   function receive(id,num,day){
     let add=Math.min(num,goals[id]-bag[id]);bag[id]+=add
     if(add>0&&bag[id]===goals[id]){
       owned++; completed[Math.floor(id/pool)]++
       if(day<a)a=day
       if(goals[id]===30&&day<b)b=day
       if(goals[id]===40&&day<c)c=day
     }
     return num-add
   }
   for(let d=1;d<=maxDay;d++){
     while(owned<size&&(pulls+1)*12<=income[d]){
       pulls++
       const u=rand(),v=rand(),w=rand(), ten=pulls%10===0
       if(!ten && rand()<material){
         coupon++
         if(full) {coupon++;converted++}
         continue
       }
       const grade=ten?(u<.8?1:2):(u<.68?0:u<.93?1:2)
       const k=Math.floor(v*count[grade]), width=3-grade
       while(completed[chosen]===pool)chosen++
       const item=chosen*pool+Math.floor(k/width)*6+[0,3,5][grade]+k%width
       const num=ten?8:w<.6?3:w<.9?5:8
       const extra=receive(item,num,d)
       dropped+=num;excess+=extra;coupon+=1+extra
     }
     if(shop&&coupon>=4&&owned<size){
       // 固定货架，策略只模拟玩家如何选购。
       const ids=[]
       for(let i=0;i<shop*6;i++){
         const id=((r+d-1)%groups*6+i)%size
         if(bag[id]<goals[id])ids.push(id)
       }
       const gap=id=>goals[id]-bag[id]
       ids.sort((x,y)=>(mode==='gold'?goals[y]-goals[x]:0)||gap(x)-gap(y)||x-y)
       for(const id of ids){
         const buy=Math.min(dailyCap,gap(id),Math.floor(coupon/4))
         if(!buy)break
         coupon-=4*buy;bought+=buy;receive(id,buy,d)
       }
     }
     if(owned===size){end=d;break}
     const i=days.indexOf(d);if(i>=0)ownedAt[i]+=owned
   }
   for(let i=0;i<days.length;i++)if(days[i]>=end)ownedAt[i]+=size
   assert.equal(coupon,pulls+converted+excess-4*bought)
   assert.equal(dropped+bought-excess,bag.reduce((a,b)=>a+b,0))
   assert(coupon>=0&&pulls*12<=income[maxDay])
   first.push(a);rare.push(b);top.push(c);all.push(end);spent.push(pulls*12)
 }
 function stats(arr){
   arr.sort((x,y)=>x-y)
   return [.1,.5,.9].map(p=>arr[Math.ceil(n*p)-1])
 }
 return {material,full,size,pace,task,shop,mode,themes,ten:income.findIndex(x=>x>=120),first:stats(first),rare:stats(rare),top:stats(top),all:stats(all),spent:stats(spent),ownedAt:ownedAt.map(x=>+(x/n).toFixed(2)),days}
}

module.exports = {simulate, n, maxDay, dailyCap}
if (require.main === module) {
  const tests=[[36,10,8,1,'nearest',3,0],[36,10,8,1],[36,10,8,2],[36,10,8,1,'nearest',3,.15,true],[36,5,3,1],[36,20,8,1],[36,10,8,0]]
  const results=tests.map(args=>simulate(...args))
  console.log(JSON.stringify({seed:20261219,n,maxDay,dailyCap,results},null,2))
}
