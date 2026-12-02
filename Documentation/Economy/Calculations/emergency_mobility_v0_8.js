/* Conditional emergency escape/delivery feasibility on actual initial routes. */
const fs=require('fs');const path=require('path');const crypto=require('crypto');
const guid=text=>[...text.matchAll(/guid: ([a-f0-9]{32})/g)].map(x=>x[1]);
const scalar=(text,key)=>text.match(new RegExp('^  '+key+': ([^\\n]+)','m'))?.[1];
function section(text,key){const match=text.match(new RegExp('^  '+key+':[^\\n]*\\n','m'));
    if(!match)return '';const rest=text.slice(match.index+match[0].length);
    const stop=rest.search(/^  [A-Za-z_]\w*:/m);return stop<0?rest:rest.slice(0,stop);}
function calculate(){
    const root='Assets/_Project/Content/Configs/Galaxy';const records=new Map();
    for(const relative of fs.readdirSync(root,{recursive:true}).filter(x=>x.endsWith('.asset'))){
        const file=path.join(root,relative),text=fs.readFileSync(file,'utf8');
        const identity=scalar(text,'id');if(!identity)continue;
        records.set(guid(fs.readFileSync(file+'.meta','utf8'))[0],{id:identity,text,path:file,
            sha256:crypto.createHash('sha256').update(text).digest('hex')});
    }
    const systems=new Map(),sectors=new Map();
    for(const [id,r]of records)if(r.text.includes('Data::SectorConfig'))for(const ref of guid(section(r.text,'systems')))
        sectors.set(ref,Number(scalar(r.text,'order')));
    for(const [id,r]of records)if(r.text.includes('Data::StarSystemConfig')){
        const planets=guid(section(r.text,'planetRefs')).map(ref=>records.get(ref)).filter(Boolean);
        const inhabited=planets.filter(p=>{
            const type=records.get(guid(scalar(p.text,'planetTypeConfig')||'')[0]);
            if(!type)throw new Error('Unresolved planet type '+p.id);
            return scalar(type.text,'isInhabited')==='1';
        });
        systems.set(id,{...r,sector:sectors.get(id),inhabitedPlanets:inhabited.map(p=>p.id)});
    }
    const routes=[];
    for(const r of records.values())if(r.text.includes('Data::RouteConfig')){
        const from=systems.get(guid(scalar(r.text,'FromSystem')||'')[0]);
        const to=systems.get(guid(scalar(r.text,'ToSystem')||'')[0]);
        if(!from||!to)throw new Error('Unresolved route '+r.id);
        routes.push({id:r.id,path:r.path,sha256:r.sha256,from:from.id,to:to.id,
            locked:Number(scalar(r.text,'IsLockedAtStart')),sector:Math.max(from.sector,to.sector),
            fuel:12+7*(Math.max(from.sector,to.sector)-1)});
    }
    const starterFile='Assets/_Project/Content/Configs/Game/newGameConfig_01.asset';
    const starter=fs.readFileSync(starterFile,'utf8');
    const base=systems.get(guid(scalar(starter,'StartSystem')||'')[0]);
    const home=[...systems.values()].filter(s=>s.sector===1);
    const nodes=new Set(home.map(s=>s.id));
    const edges=routes.filter(r=>!r.locked&&nodes.has(r.from)&&nodes.has(r.to));
    const distance=new Map([[base.id,0]]),pending=new Set([base.id]);
    while(pending.size){const current=[...pending].sort((a,b)=>distance.get(a)-distance.get(b))[0];pending.delete(current);
        for(const edge of edges.filter(e=>e.from===current||e.to===current)){
            const to=edge.from===current?edge.to:edge.from,next=distance.get(current)+edge.fuel;
            if(!distance.has(to)||next<distance.get(to)){distance.set(to,next);pending.add(to);}
        }
    }
    const tankCapacity=38;
    const targets=home.filter(s=>s.id!==base.id&&s.inhabitedPlanets.length).map(s=>({systemId:s.id,
        planets:s.inhabitedPlanets,fuel:distance.get(s.id)??null,
        reachableWithoutRefuel:distance.has(s.id)&&distance.get(s.id)<=tankCapacity}));
    if(systems.size!==51||home.length!==5||targets.length!==4)throw new Error('Unexpected galaxy snapshot counts');
    const deliveryFile='Assets/_Project/Content/Configs/Mission/MissionTemplates/mission_delivery_basic_01.asset';
    const template=fs.readFileSync(deliveryFile,'utf8');
    const multiplier=Number(scalar(template,'fuelRewardDeflator'));
    if(!Number.isFinite(multiplier))throw new Error('Missing delivery multiplier');
    const ownMinimumParts=393+337,ownTankFill=tankCapacity*3;
    const levelOneRepair=require('./post_death_repair_snapshot_v0_8.json').rows[0].fullOrdinaryRepairCredits;
    const nearest=targets.filter(t=>t.reachableWithoutRefuel).sort((a,b)=>a.fuel-b.fuel).slice(0,1);
    return {version:'emergency-mobility-v0.8',numericalStatus:'ASSUMPTION',requirement:'ECO-088',
        homeSystemAssumption:base.id,homeSystemPath:base.path,starterFile,targets,
        reachableTargetCount:targets.filter(r=>r.reachableWithoutRefuel).length,
        routeRows:edges,allRouteCount:routes.length,
        proposedLogicalFields:{engineLevel:1,tankLevel:1,tankCapacity,initialFuel:tankCapacity,
            resaleAllowed:false,maximumLoanEngineCount:1,maximumLoanTankCount:1,debtCredits:0,
            engineConfigReference:'ship_engine_industrial_L01_01',tankConfigReference:'ship_tank_industrial_L01_01'},
        deliveryPriceSource:{path:deliveryFile,fuelRewardDeflator:multiplier},
        shortestDeliveryExample:nearest.map(t=>({targetSystemId:t.systemId,fuel:t.fuel,firstFuelGrantValueCredits:tankCapacity*3,
                grossCurrentFormulaCredits:Math.ceil(t.fuel*multiplier),
                futureRoundTripFuelCredits:2*t.fuel*3,
                netAfterFutureRoundTripFuel:Math.ceil(t.fuel*multiplier)-2*t.fuel*3,
                candidateOwnedEngineAndTankCredits:ownMinimumParts,fillOwnedTankCredits:ownTankFill,
                conservativeJobsToReplaceLoans:Math.ceil((ownMinimumParts+ownTankFill)/
                    (Math.ceil(t.fuel*multiplier)-2*t.fuel*3)),
                levelOneOrdinaryRepairCredits:levelOneRepair,
                conservativeJobsToReplaceAndRepair:Math.ceil((ownMinimumParts+ownTankFill+levelOneRepair)/
                    (Math.ceil(t.fuel*multiplier)-2*t.fuel*3))})),
        limitations:['Return to the new-game system is a location assumption; no dedicated respawn config is implemented',
            'All sector-1 systems are assumed discovered/allied; runtime capture can invalidate these targets',
            'A reachable target does not guarantee a current mission offer',
            'Mission cargo is granted on acceptance by existing code, but available cargo space still matters',
            'Existing delivery formula is a comparison, not a final mission price proposal',
            'Full tank 38 is the minimal proposed level-1 tank, not its current asset value 100–120',
            'No loan item metadata, sell prohibition, respawn or fuel grant is applied to Unity']};
}
module.exports={calculate};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,
    'emergency_mobility_snapshot_v0_8.json'),JSON.stringify(result,null,2)+'\n');
    process.stdout.write(JSON.stringify({base:result.homeSystemAssumption,targets:result.targets,
        shortestDelivery:result.shortestDeliveryExample})+'\n');}
