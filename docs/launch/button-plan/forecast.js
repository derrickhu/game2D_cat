// 离线策划试算。与游戏、账户和广告接口完全隔离。金额均用整数。
function forecast(levels, cfg) {
  const {runs, pace, task, cost, need, shop}=cfg
  const n=12, price=4, cap=2, days=[1,3,7,14,30]
  let seed=20261219
  function roll(){
    seed=(Math.imul(1664525,seed)+1013904223)>>>0
    return seed/4294967296
  }
  const first=[],full=[],draws=[],rests=[]
  const stats=days.map(day=>({day,has:0,count:0,exchange:0,spent:0,tickets:0,extra:0}))
  const income=[0]
  for (let d=1;d<=90;d++)
    income[d]=income[d-1]+task+levels.slice((d-1)*pace,d*pace).reduce((x,y)=>x+y,0)
  for(let r=0;r<runs;r++){
    const pieces=new Uint8Array(n)
    let owned=0, tickets=0, pulls=0, extra=0, trade=0, gross=0, firstAt=91, endAt=91
    // 随机入场日，所有人共享同一份按日期轮换的商品表。
    const offset=r%3
    for(let day=1;day<=90;day++){
      while(owned<n && (pulls+1)*cost<=income[day]){
        const id=Math.floor(roll()*n), u=roll()
        pulls++
        const qty=pulls%10===0?4:u<.7?1:u<.95?2:4
        const fit=Math.min(qty,need-pieces[id])
        gross+=qty
        tickets+=1+qty-fit
        extra+=qty-fit
        pieces[id]+=fit
        if(fit && pieces[id]===need)owned++
      }
      if(shop && tickets>=price && owned<n){
        // 仅为模拟玩家的购买行为。商品排期与掉落概率不读取进度。
        const start=(day-1+offset)%3*4
        const offers=[]
        for(let i=0;i<shop*4;i++){
          const id=(start+i)%n
          if(pieces[id]<need)offers.push(id)
        }
        offers.sort((a,b)=>pieces[b]-pieces[a]||a-b)
        for(const id of offers){
          const buy=Math.min(cap,need-pieces[id],Math.floor(tickets/price))
          if(!buy)break
          pieces[id]+=buy
          tickets-=buy*price
          trade+=buy
          if(pieces[id]===need)owned++
        }
      }
      if(owned>0 && firstAt===91)firstAt=day
      if(owned===n && endAt===91)endAt=day
      const index=days.indexOf(day)
      if(index>=0){
        const t=stats[index]
        t.has+=Number(owned>0)
        t.count+=owned
        t.exchange+=trade
        t.spent+=cost*pulls
        t.tickets+=tickets
        t.extra+=extra
      }
      if(owned===n && day>=30)break
    }
    if(tickets!==pulls+extra-price*trade || tickets<0 ||
       gross+trade-extra!==pieces.reduce((a,b)=>a+b,0) ||
       owned!==pieces.filter(x=>x===need).length)throw Error('账目不一致')
    first.push(firstAt)
    full.push(endAt)
    draws.push(pulls)
    rests.push(tickets)
  }
  for(const t of stats){
    for(const k of ['count','has','exchange','spent','tickets','extra'])t[k]/=runs
    t.income=income[t.day]
  }
  function summary(a){
    a.sort((x,y)=>x-y)
    return [.1,.5,.9].map(q=>a[Math.ceil(runs*q)-1])
  }
  return {first:summary(first),full:summary(full),pulls:summary(draws),left:summary(rests),stats,ten:income.findIndex(x=>x>=cost*10)}
}
if(typeof module!=='undefined') module.exports=forecast
