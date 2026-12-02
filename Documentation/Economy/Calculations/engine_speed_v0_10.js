/* Engine-only speed proposal. No mass/hull speed coefficient (ECO-090).
 * NPC engine selection and player upgrade variants are explicit asset data.
 */
const fs=require('fs');const path=require('path');const crypto=require('crypto');
const source=require('./loot_source_snapshot_v0_3.json');
const integer=require('./weapon_semantics_snapshot_v0_9.json');
const scalar=(text,key)=>Number(text.match(new RegExp('^  '+key+': ([0-9.]+)','m'))?.[1]);
function calculate(){
    const engines=Object.values(source.equipment).filter(item=>item.kind==='component'&&item.slot===0);
    const rows=engines.map(item=>{
        const text=fs.readFileSync(item.path,'utf8'),level=item.level;
        const variant=item.enemyOnly?'industrial':item.id.match(/ship_engine_(industrial|expedition|advanced)_/)[1];
        const central=variant==='industrial'?120-6*(level-1):variant==='expedition'?140+5*(level-1):160+6*(level-1);
        const durability=Math.round((100+25*(level-1))*(variant==='industrial'?1.4:variant==='advanced'?.85:1));
        return {assetId:item.id,path:item.path,guid:item.guid,level,variant,enemyOnly:!!item.enemyOnly,
            sourceSha256:crypto.createHash('sha256').update(text).digest('hex'),
            original:{SpeedMin:scalar(text,'SpeedMin'),SpeedMax:scalar(text,'SpeedMax'),
                MaximumDurability:scalar(text,'MaximumDurability')},
            values:{SpeedMin:central-1,SpeedMax:central+1,MaximumDurability:durability},
            basis:item.enemyOnly?'Same NPC speed/durability curve across three factions':
                variant==='industrial'?'Slower durable NPC/workhorse variant; existing equipment damage must matter':
                    'Player-market speed and durability both grow across levels'};
    });
    const groupRows=[];
    for(let level=1;level<=10;level++){
        const tag=String(level).padStart(2,'0'),id='equipment_group_ally_L'+tag+'_01';
        const file='Assets/_Project/Content/Configs/Ship/EquipmentGroups/'+id+'.asset',text=fs.readFileSync(file,'utf8');
        const slots=[...text.matchAll(/^  - Slot: (\d+)/gm)],index=slots.findIndex(m=>+m[1]===0);
        if(index<0)throw new Error('Missing engine group '+id);
        const end=index+1<slots.length?slots[index+1].index:text.length;
        const previousGuids=[...text.slice(slots[index].index,end).matchAll(/guid: ([a-f0-9]+)/g)].map(m=>m[1]);
        const selected=rows.find(row=>row.assetId==='ship_engine_industrial_L'+tag+'_01');
        if(!previousGuids.includes(selected.guid))throw new Error('NPC engine not in current group '+id);
        groupRows.push({assetId:id,path:file,sourceSha256:crypto.createHash('sha256').update(text).digest('hex'),level,
            field:'slotGroups',index,subfield:'Equipment',previousGuids,
            values:[{fileID:11400000,guid:selected.guid,type:2}],
            affectedActorIds:source.actors.filter(a=>a.equipmentGroup===id).map(a=>a.id)});
    }
    const checks=[];
    for(let level=1;level<10;level++){
        const weak=rows.filter(r=>r.level===level&&(r.enemyOnly||r.variant==='industrial'));
        const strong=rows.filter(r=>r.level===level+1&&(r.enemyOnly||r.variant==='industrial'));
        checks.push({weakerLevel:level,strongerLevel:level+1,
            weakerMinimum:Math.min(...weak.map(r=>r.values.SpeedMin)),
            strongerMaximum:Math.max(...strong.map(r=>r.values.SpeedMax)),
            guaranteedSpeedGap:Math.min(...weak.map(r=>r.values.SpeedMin))-Math.max(...strong.map(r=>r.values.SpeedMax))});
    }
    if(checks.some(r=>r.guaranteedSpeedGap<=0))throw new Error('NPC level speed overlap');
    const movementFile='Assets/_Project/Content/Configs/Game/shipMovementConfig_01.asset';
    const movement=fs.readFileSync(movementFile,'utf8'),speedMultiplier=scalar(movement,'speedMultiplier');
    const motion=[];
    for(let level=1;level<=10;level++){
        const select=variant=>rows.find(r=>r.level===level&&!r.enemyOnly&&r.variant===variant);
        const npc=select('industrial'),player=select('expedition'),fast=select('advanced');
        const typical=value=>(value.values.SpeedMin+value.values.SpeedMax)/2*speedMultiplier;
        const hullFile=source.hulls['hull_ally_ranger_L'+String(level).padStart(2,'0')+'_01'].path;
        const hull=fs.readFileSync(hullFile,'utf8');
        motion.push({level,npcSpeed:typical(npc),playerExpeditionSpeed:typical(player),playerAdvancedSpeed:typical(fast),
            thousandUnitStraightRouteSeconds:{npc:1000/typical(npc),expedition:1000/typical(player),advanced:1000/typical(fast)},
            currentHullAcceleration:[scalar(hull,'AccelerationMin'),scalar(hull,'AccelerationMax')],
            hullTurnRadius:scalar(hull,'TurnRadius')});
    }
    const separation=[];
    for(let level=3;level<=10;level++){
        const weak=motion[level-3],strong=motion[level-1],vp=strong.playerExpeditionSpeed;
        // Conservative engine rolls, not nominal values: weak minimum vs strong maximum.
        const vw=weak.npcSpeed-1,vs=strong.npcSpeed+1;
        const enemyRanges=rank=>Object.values(source.equipment).filter(w=>w.kind==='weapon'&&w.enemyOnly&&w.level===rank)
            .map(w=>{const t=fs.readFileSync(w.path,'utf8');return [scalar(t,'rangeMin'),scalar(t,'rangeMax')];});
        const weakRange=Math.min(...enemyRanges(level-2).map(r=>r[0]));
        const strongRange=Math.max(...enemyRanges(level).map(r=>r[1]));
        const playerGunRanges=integer.proposedGroups.filter(g=>g.id.includes('ranger_L'+String(level).padStart(2,'0')+'_'))
            .flatMap(g=>g.weapons.map(id=>scalar(fs.readFileSync(source.equipment[id].path,'utf8'),'rangeMin')));
        const firingDistance=Math.min(weakRange,...playerGunRanges);
        const initialDistance=strongRange+50,requiredGap=strongRange-firingDistance+10;
        const runSeconds=Math.max(0,((requiredGap*(vp+vw)/(vw-vs))-(initialDistance-firingDistance))/(2*vp));
        const returnSeconds=(initialDistance+(vp-vw)*runSeconds-firingDistance)/(vp+vw);
        separation.push({level,weakLevel:level-2,weakSpeed:vw,strongSpeed:vs,playerSpeed:vp,
            initialDistance,firingDistance,strongRange,requiredGap,
            idealRunawaySeconds:runSeconds,idealReturnSeconds:returnSeconds,
            idealSecondsUntilSeparatedEngagement:runSeconds+returnSeconds,
            note:'Straight-line ideal reversal; no turn route, firing, acceleration, obstacles or target AI. Not a verified combat maneuver.'});
    }
    return {version:'engine-speed-v0.10',numericalStatus:'ASSUMPTION',requirements:['ECO-068','ECO-090'],
        rows,groupRows,checks,motion,separation,
        limitations:['Only existing engine fields and EquipmentGroup references; no hull speed factor or new engine asset',
            'Industrial engines become slower but more durable; Expedition/Advanced improve in both speed and durability',
            'Current code does not establish combat wear of engines; durability benefit requires the documented equipment-damage mechanic',
            'Higher-tier Industrial speed is not an upgrade; it is a durable NPC/workhorse choice',
            'Price, effective durability loss, range and movement-time budgets require joint repricing',
            'Straight-route times omit curved routes, takeoff/landing and obstacles; old 35 seconds is not validated by this table',
            'Level-1 duplicates cannot be separated by a level speed difference; initial positions/AI/weapon ranges matter',
            'Shared level-1 engine changes can affect tutorial equipment; new-game travel must be checked after asset application']};
}
module.exports={calculate};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,'engine_speed_snapshot_v0_10.json'),
    JSON.stringify(result,null,2)+'\n');process.stdout.write(JSON.stringify({engineRows:result.rows.length,
        groupRows:result.groupRows.length,gaps:result.checks.map(r=>r.guaranteedSpeedGap),motion:result.motion,
        separation:result.separation.map(r=>({level:r.level,seconds:r.idealSecondsUntilSeparatedEngagement}))})+'\n');}
