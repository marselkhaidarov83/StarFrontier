const fs=require('fs'),path=require('path');
const graph=JSON.parse(fs.readFileSync(path.join(__dirname,'route_graph_source_snapshot_v0_31.json'),'utf8'));

const tankMin=[38,52,66,80,94,108,122,136,150,152],tankMax=[39,53,67,81,95,109,123,137,151,154];
function treePaths(graph,level){
 const ids=graph.worlds.filter(x=>x.sector<=level).map(x=>x.id),set=new Set(ids),adj=new Map(ids.map(x=>[x,[]]));
 for(let e of graph.edges.filter(x=>set.has(x.from)&&set.has(x.to))){adj.get(e.from).push({to:e.to,fuel:e.candidateFuel,id:e.id});adj.get(e.to).push({to:e.from,fuel:e.candidateFuel,id:e.id});}
 const result=new Map();for(let start of ids){let found=new Map([[start,[]]]),queue=[start];for(let n of queue)for(let e of adj.get(n)){if(found.has(e.to))continue;found.set(e.to,[...found.get(n),e]);queue.push(e.to)}if(found.size!==ids.length)throw Error('Disconnected');for(let [to,edges] of found)result.set(start+'|'+to,edges)}
 return result;
}
function journey(edges,capacity,unsafe,requireRetreat){
 if(!edges.length)return {hops:0,fuel:0,stops:0,travelMin:0,requiredAtTarget:0};
 let fuel=capacity,stops=0,sum=0;
 for(let i=0;i<edges.length;i++){
  // Minimum fuel until next safe refuel, including the last hop as retreat reserve.
  let needed=0,end=i;for(;end<edges.length;end++){needed+=edges[end].fuel;if(end===edges.length-1){if(requireRetreat)needed+=edges[end].fuel;break;}if(!unsafe.has(edges[end].to))break;}
  if(needed>capacity)return null;
  if(fuel<needed){if(i>0&&unsafe.has(edges[i-1].to))return null;fuel=capacity;stops++;}
  fuel-=edges[i].fuel;sum+=edges[i].fuel;if(fuel<0)throw Error('Negative fuel');
 }
 if(requireRetreat&&fuel<edges.at(-1).fuel)throw Error('Missing reserve');
 return {hops:edges.length,fuel:sum,stops,travelMin:(15*edges.length+35*stops)/60,requiredAtTarget:requireRetreat?edges.at(-1).fuel:0};
}
const quant=(a,p)=>{a=a.slice().sort((x,y)=>x-y);return a.length?a[Math.max(0,Math.ceil(p*a.length)-1)]:null};
function summarize(graph){
 let rows=[];
 for(let L=1;L<=10;L++){
  let paths=treePaths(graph,L),all=[...paths.values()].filter(x=>x.length);
  for(let tank of [tankMin[L-1],tankMax[L-1]]){
   for(let stress of ['onlyTarget','lastIntermediate','lastTwoIntermediates']){
    let results=[];
    for(let path of all){let unsafe=new Set([path.at(-1).to]);if(stress!=='onlyTarget'&&path.length>=2)unsafe.add(path.at(-2).to);if(stress==='lastTwoIntermediates'&&path.length>=3)unsafe.add(path.at(-3).to);let result=journey(path,tank,unsafe,true);if(result)results.push(result)}
    rows.push({level:L,tank,stress,pairs:all.length,reachable:results.length,reachability:results.length/all.length,p50Hops:quant(results.map(x=>x.hops),.5),p90Hops:quant(results.map(x=>x.hops),.9),p50Fuel:quant(results.map(x=>x.fuel),.5),p90Fuel:quant(results.map(x=>x.fuel),.9),p50Stops:quant(results.map(x=>x.stops),.5),p90Stops:quant(results.map(x=>x.stops),.9),p50TravelMin:quant(results.map(x=>x.travelMin),.5),p90TravelMin:quant(results.map(x=>x.travelMin),.9),p90Plus30SecondsPerHop:quant(results.map(x=>x.travelMin+.5*x.hops),.9),p90Plus60SecondsPerHop:quant(results.map(x=>x.travelMin+x.hops),.9)});
   }
  }
 }
 return rows;
}

const rows=summarize(graph);fs.writeFileSync(path.join(__dirname,'route_response_snapshot_v0_31.json'),JSON.stringify({rows},null,2)+'\n');
