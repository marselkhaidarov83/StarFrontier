// Economy v0.93: isolated calculation patch, never edits Unity assets or original scripts.
const fs=require('fs'),path=require('path'),crypto=require('crypto'),cp=require('child_process');
const historicalRef='70615a69b823efd1b912633f618cbabaca669a34';
function replaceOnce(s,a,b){if(s.split(a).length!==2)throw Error('Missing/ambiguous patch: '+a);return s.replace(a,b);}
function validPending(hits){
 for(const [frame,events] of hits){const valid=events.filter(h=>h.target.hull>0&&(!h.beam||h.shooter.hull>0));if(valid.length)hits.set(frame,valid);else hits.delete(frame);}
 return hits.size;
}
function patchSortie(s){
 // Extend ONLY the terminal projectile drain, never the active encounter horizon.
 s=replaceOnce(s,'for(let frame=0;frame<=60*240;frame++){','for(let frame=0;frame<=60*240 || (!enemies.some(e=>e.hull>0)&&hits.size>0);frame++){');
 s=replaceOnce(s,'if(!foes.length && !hits.size){ended=true;break;}','if(!foes.length && !validPending(hits)){ended=true;break;} if(frame>=60*240&&!foes.length)continue;');
 s=replaceOnce(s,'const enemyDead=deaths.filter(d=>d.victim.side===\'enemy\');','if(!ended&&!retreated&&player.hull>0&&!enemies.some(e=>e.hull>0)&&!validPending(hits))ended=true;\n    const enemyDead=deaths.filter(d=>d.victim.side===\'enemy\');');
 // Avoid declaring victory if a newly added target exists; valid hostile hits still resolve in frame order.
 return 'const validPending='+validPending.toString()+';\n'+s;
}
function patchBudget(s,maxTrips){
 if(!Number.isInteger(maxTrips)||maxTrips<18||maxTrips>180)throw Error('invalid trip budget');
 s=replaceOnce(s,'for(let trip=0;trip<18;trip++){','for(let trip=0;trip<'+maxTrips+';trip++){');
 s=replaceOnce(s,'let ranks=full.slice(),clock=(seed*17+systemIndex*23)%period;','let ranks=full.slice(),clock=(seed*17+systemIndex*23)%period;');
 s=replaceOnce(s,'if(b.timeout)break;','if(b.timeout){out.terminal="timeout";break;}');
 s=replaceOnce(s,'return out;\n}', 'out.remainingRanks=ranks.slice();out.clock=clock;out.terminal=out.cleared?"cleared":(out.terminal||"trip_budget");return out;\n}');
 return s;
}
function makeLoader(root,assetRef,mode,maxTrips){
 const calcDir=path.join(root,'Documentation/Economy/Calculations'), cache=new Map(),assets=new Map();
 function readAsset(p){let key=String(p).replace(/\\/g,'/');if(!assets.has(key))assets.set(key,cp.execFileSync('git',['show',assetRef+':'+key],{cwd:root,maxBuffer:64*1024*1024}));return assets.get(key);}
 const legacyFs={...fs,readFileSync(p,opt){const key=String(p).replace(/\\/g,'/');if(key.startsWith('Assets/')){let b=readAsset(key);return typeof opt==='string'?b.toString(opt):b;}return fs.readFileSync(p,opt);},
 readdirSync(p,opt){const key=String(p).replace(/\\/g,'/');if(!key.startsWith('Assets/'))return fs.readdirSync(p,opt);const rows=cp.execFileSync('git',['ls-tree','-r','--name-only',assetRef,'--',key],{cwd:root,encoding:'utf8'}).trim().split('\n').filter(Boolean).map(x=>x.slice(key.length+1));return opt?.recursive?rows:[...new Set(rows.map(x=>x.split('/')[0]))];}};
 function load(file){if(!path.extname(file))file+=fs.existsSync(file+'.js')?'.js':'.json';if(cache.has(file))return cache.get(file).exports;
 const mod={exports:{}};cache.set(file,mod);
 if(file.endsWith('.json')){mod.exports=JSON.parse(fs.readFileSync(file,'utf8'));return mod.exports;}
 let src=fs.readFileSync(file,'utf8');if(mode==='fixed'&&file.endsWith('/mixed_sortie_v0_14.js'))src=patchSortie(src);
 if(mode==='fixed'&&file.endsWith('/liberation_budget_v0_14.js'))src=patchBudget(src,maxTrips);
 const req=n=>n==='fs'?legacyFs:n.startsWith('.')?load(path.resolve(path.dirname(file),n)):require(n);
 new Function('require','module','exports','__dirname','__filename',src)(req,mod,mod.exports,path.dirname(file),file);return mod.exports;
 }
 return {get:n=>load(path.join(calcDir,n)),assetHashes:()=>Object.fromEntries([...assets].map(([p,b])=>[p,crypto.createHash('sha256').update(b).digest('hex')]))};
}
function run(root,maxTrips=54,from=0,to=3){
 const dir=path.join(root,'Documentation/Economy/Calculations');
 const audit=JSON.parse(fs.readFileSync(path.join(dir,'campaign_failed_paths_audit_v0_92.json'),'utf8'));
 const prior=JSON.parse(fs.readFileSync(path.join(dir,'liberation_interval_snapshot_v0_15.json'),'utf8'));
 const old=makeLoader(root,historicalRef,'old',18),fixed=makeLoader(root,historicalRef,'fixed',maxTrips);
 const a=old.get('liberation_budget_v0_14.js'),b=fixed.get('liberation_budget_v0_14.js');
 const order=a.frontier(),fixedOrder=b.frontier();if(JSON.stringify(order)!==JSON.stringify(fixedOrder)||order.length!==46)throw Error('frontier mismatch');
 const known=audit.historical;
 const fields=['cleared','trips','wonWithPersonal','personal','enemyKills','paid','enemyGear','loot','fuel','repair','loss','seconds','retreats','deaths','alliedDeaths','respawn','resources','initial'];
 const params=level=>({count:0,delay:0,period:prior.periods[level-1],perimeter:true,adjustRange:true,runtimeHold:true,withdrawAtLimit:true});
 const compare=(x,y)=>fields.filter(k=>JSON.stringify(x[k])!==JSON.stringify(y[k]));
 // Fail closed: reproduce all three exact detailed historical failures before expanding the cohort.
 const baselineChecks=known.map(x=>{let y=a.runSystem(x.level,x.site,x.seed,params(x.level),a.makeInputs(x.level));let diff=compare(x,y);if(diff.length)throw Error('historical replay differs '+x.seed+' '+diff.join(','));return {seed:x.seed,site:x.site,match:true};});
 const rows=audit.rows.slice(from,to).map(x=>{
  if(order[x.site].to!==x.system)throw Error('site identity mismatch');
  const p=params(x.level),baseline=a.runSystem(x.level,x.site,x.seed,p,a.makeInputs(x.level));
  if(baseline.cleared)throw Error('original failure not reproduced '+x.seed);
  const retry=b.runSystem(x.level,x.site,x.seed,p,b.makeInputs(x.level));
  if(retry.enemyKills+retry.remainingRanks.length!==retry.initial+retry.respawn)throw Error('population invariant');
  if(retry.cleared!==Boolean(retry.wonWithPersonal)||retry.paid>retry.personal)throw Error('reward invariant');
  return {seed:x.seed,site:x.site,system:x.system,level:x.level,baseline,retry};
 });
 const oldHashes=old.assetHashes(),fixedHashes=fixed.assetHashes();for(const [p,h] of Object.entries(fixedHashes))if(oldHashes[p]&&oldHashes[p]!==h)throw Error('asset mismatch '+p);
 return {version:'v0.93',historicalRef,maxTrips,from,to,baselineChecks,rows,assetHashes:fixedHashes,limitations:['Only first failed system replays, not full subsequent campaign or wallet.','Old scenario reconstructs surviving ranks between sorties, not persistent per-NPC HP; no guaranteed ranger support.','Loot at original prices, requires v0.16 item-level repricing before integrated economy.']};
}
module.exports={validPending,patchSortie,patchBudget,makeLoader,run};
if(require.main===module){
 const root=process.cwd(),[from='0',to='3',max='54']=process.argv.slice(2);
 const result=run(root,Number(max),Number(from),Number(to));
 fs.writeFileSync(path.join(__dirname,'campaign_recovery_v0_93_'+from+'_'+to+'.json'),JSON.stringify(result,null,2)+'\n');
}
