/* 从项目根目录运行 node docs/launch/button-plan/replay.cjs。仅在本地重放，绝不改写游戏数据。 */
const fs = require("node:fs")
const path = require("node:path")
const forecast = require("./forecast.js")
const rows = fs.readFileSync(path.join(__dirname,"../../balance/levels.csv"),"utf8").trim().split(/\r?\n/).slice(1)
const levels = rows.map(row=>Number(row.split(",")[2]))
if (levels.length!==1000 || !levels.every(Number.isInteger)) throw Error("关卡数据不完整")
const html = fs.readFileSync(path.join(__dirname,"index.html"),"utf8")
if(!html.includes(fs.readFileSync(path.join(__dirname,"forecast.js"),"utf8").trim()) ||
    !html.includes(levels.join(""))) throw Error("离线页需同步模拟脚本及关卡列数")
const alternatives=[[5,3,12,12,1],[10,8,12,12,1],[10,8,12,12,2],[10,8,12,12,0],[20,8,12,12,1],[10,8,15,12,1],[10,8,12,16,1]]
for(const [pace,task,cost,need,shop] of alternatives){
  const cfg={runs:10000,pace,task,cost,need,shop}
  console.log(JSON.stringify({cfg,...forecast(levels,cfg)}))
}
