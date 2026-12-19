// node docs/launch/spool106/replay.cjs > docs/launch/spool106/results.json
// 复用 1.0.104 的抽奖、兑换与固定关卡模型。只比较配方需求和抽取，不假设玩家的制作优先级。
const fs = require('node:fs')
const path = require('node:path')
const assert = require('node:assert/strict')
const {simulate, n, maxDay, dailyCap} = require('../studio-live/replay.cjs')
const read = file => fs.readFileSync(path.resolve(__dirname, file), 'utf8')
const data = '../../../Assets/DressSort/Scripts/Data/'
const current = Number(read(data+'StudioCatalog.cs').match(/MaterialPercent = (\d+)/)[1]) / 100
const codes = ['cloth','hair','red','yellow','blue','black','lace','star']
const levels = read('../../balance/levels.csv').trim().split(/\r?\n/).slice(1).map(row => row.split(',').slice(14,22).map(Number))
const sum = list => list.reduce((a,b)=>a+b,0)
assert.equal(sum(levels.flat()),1152)
const recipes = Array.from(read(data+'CraftCatalog.cs').matchAll(/\{ "(spool_\d+)", Need\(([^)]*)\) \}, \/\/ (\S+)/g),
  ([,id,args,name])=>{
    const pairs = Object.fromEntries(args.split(', ').map(x=>x.split(': ')))
    const cost = codes.map(key=>Number(pairs[key]||0))
    assert.equal(Object.keys(pairs).length,cost.filter(x=>x>0).length)
    return {id,name,cost,units:sum(cost)}
  })
assert.equal(new Set(recipes.map(x=>x.id)).size,40)
const demand = codes.map((_,m)=>sum(recipes.map(x=>x.cost[m])))
// 某一款从零库存开始，连续首通、不翻倍、不计任何其他来源。首关材料留给教学。
function waitFor(cost, start) {
  const stock=codes.map(()=>0)
  for(let i=start;i<levels.length;i++) {
    levels[i].forEach((x,m)=>stock[m]+=x)
    if(cost.every((x,m)=>stock[m]>=x)) return i-start+1
  }
  return Infinity
}
const startEmpty = {}
for (const units of [...new Set(recipes.map(x=>x.units))].sort((a,b)=>a-b)) {
  const waits = []
  for (const r of recipes.filter(x=>x.units===units)) {
    for (let s=1;s<=800;s++) waits.push(waitFor(r.cost,s))
  }
  waits.sort((a,b)=>a-b)
  startEmpty[units]=[.1,.5,.9].map(p=>waits[Math.ceil(waits.length*p)-1])
}
const runs=[]
for(const rate of [.15,current]) {
  const perTen = {materials:+(9*rate).toFixed(3), pieces:+(8+9*(1-rate)*4.1).toFixed(3)}
  for (const shop of [1,2,0]) {
    const result = simulate(36,10,8,shop,'nearest',3,rate)
    runs.push({perTen,...result})
  }
}
console.log(JSON.stringify({seed:20261219,n,maxDay,dailyCap,codes,demand,total:sum(demand),
  starterAfterTutorial:waitFor(recipes.find(x=>x.id==='spool_36').cost,1),startEmpty,runs,recipes},null,2))
