/* One input boundary for the campaign. Does not run Unity or edit game assets.
 * Source values and numerical candidates are deliberately kept separate.
 */
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const cp = require('child_process');
const source = require('./loot_source_snapshot_v0_3.json');
const player = require('./player_typical_profile_snapshot_v0_11.json');
const health = require('./trio_calibration_snapshot_v0_12.json');
const engines = require('./engine_speed_snapshot_v0_10.json');
const {calculate: guard} = require('./combat_source_guard_v0_12.js');
const hash = body => crypto.createHash('sha256').update(body).digest('hex');
const scalar = (body, key) => {
    const match = body.match(new RegExp('^  ' + key + ': (-?[0-9.]+)', 'm'));
    if (!match) throw new Error('Missing scalar ' + key);
    return Number(match[1]);
};
function calculate() {
    const root = 'Assets/_Project/Content/Configs';
    const files = fs.readdirSync(root, {recursive:true}).filter(p => p.endsWith('.asset'));
    const guids = new Map(), texts = new Map(), used = new Map();
    for (const relative of files) {
        const file = path.join(root, relative), meta = file + '.meta';
        if (fs.existsSync(meta)) guids.set(fs.readFileSync(meta,'utf8').match(/^guid: (\w+)/m)[1], file);
    }
    function read(file) {
        if (!texts.has(file)) texts.set(file,fs.readFileSync(file,'utf8'));
        used.set(file,hash(texts.get(file))); return texts.get(file);
    }
    function resolve(guid) {
        const file = guids.get(guid); if (!file) throw new Error('Unresolved GUID '+guid);
        return {file,body:read(file)};
    }
    const proposedWeapons = new Map(player.proposedWeapons.map(w=>[w.id,w]));
    const proposedGroups = new Map(player.proposedGroups.map(g=>[g.id,g]));
    const weaponGroupRows=player.proposedGroups.map(group=>{
        const relative=files.find(p=>path.basename(p,'.asset')===group.id);
        if(!relative)throw new Error('Missing proposed weapon group '+group.id);
        const file=path.join(root,relative);read(file);
        return {...group,path:file};
    });
    const overrides = new Map();
    function propose(file, fields, origin) {
        const previous = overrides.get(file) || {path:file,values:{},origins:[]};
        for (const [field,value] of Object.entries(fields)) {
            if (field in previous.values && previous.values[field] !== value) throw new Error('Conflicting field '+file+'/'+field);
            previous.values[field]=value;
        }
        previous.origins.push(origin); overrides.set(file,previous);
    }
    for (const w of player.proposedWeapons) propose(w.path,{baseDamageMin:w.baseDamageMin,baseDamageMax:w.baseDamageMax},'v0.11 weapon');
    for (const h of health.proposedHealthAssets) propose(h.path,h.values,'v0.12 health');
    for (const e of engines.rows) propose(e.path,e.values,'v0.10 engine');
    for (const e of engines.groupRows) propose(e.path,{[e.field]:{index:e.index,subfield:e.subfield,values:e.values}},'v0.10 engine selection');
    const roleHealthRows=[];
    // Numerical assumption: preserve each original role/ranger hull ratio.
    // No new speed, damage or shield multiplier is attached to the hull.
    for (const actor of source.actors.filter(a=>!a.enemy&&!a.id.startsWith('ally_ranger_'))) {
        const tag=String(actor.level).padStart(2,'0');
        const ranger=source.hulls['hull_ally_ranger_L'+tag+'_01'];
        const reference=read(ranger.path),candidate=health.healthRows.find(h=>h.level===actor.level);
        for(const h of actor.hulls){
            const file=source.hulls[h.hullId].path,body=read(file);
            const minRatio=scalar(body,'MaximumHullMin')/scalar(reference,'MaximumHullMin');
            const maxRatio=scalar(body,'MaximumHullMax')/scalar(reference,'MaximumHullMax');
            const values={MaximumHullMin:Math.round(candidate.hullMin*minRatio),MaximumHullMax:Math.round(candidate.hullMax*maxRatio)};
            if(values.MaximumHullMin<=0||values.MaximumHullMax<values.MaximumHullMin)throw new Error('Invalid role hull '+h.hullId);
            propose(file,values,'v0.13 role/ranger ratio ASSUMPTION');
            roleHealthRows.push({id:h.hullId,actorId:actor.id,level:actor.level,path:file,minRatio,maxRatio,values,numericalStatus:'ASSUMPTION_NOT_COMBAT_CALIBRATED'});
        }
    }
    const allies = source.actors.filter(a=>!a.enemy).map(actor=>{
        const body=read(actor.path), role=scalar(body,'role');
        const scenarios=[...body.matchAll(/- scenario: (\d+)\s+behaviorConfig: \{[^}]*guid: (\w+)/g)].map(([,id,guid])=>{
            const resolved=resolve(guid);
            return {scenario:Number(id),path:resolved.file,weights:[...resolved.body.matchAll(/- behaviorType: (\d+)\s+weight: (\d+)/g)]
                .map(([,type,weight])=>({behaviorType:Number(type),weight:Number(weight)}))};
        });
        const groups=actor.weaponGroups.map(id=>{
            const file=files.find(p=>path.basename(p,'.asset')===id);
            if(!file)throw new Error('Missing group '+id);
            const body=read(path.join(root,file));
            const section=body.split('  weaponConfigs:')[1];
            if(!section)throw new Error('Missing weapon configs '+id);
            const original=[...section.matchAll(/guid: (\w+)/g)].map(([,guid])=>{
                const resolved=resolve(guid); return resolved.body.match(/^  id: (.+)/m)[1];
            });
            const selected=proposedGroups.get(id)?.weapons || original;
            const count=proposedGroups.get(id)?.weaponCount ?? scalar(body,'weaponCount');
            const guns=selected.slice(0,count).map(weapon=>{
                const w=proposedWeapons.get(weapon); if(!w)throw new Error('Missing candidate weapon '+weapon);
                const hits=[3,4].includes(w.shotType)?1:w.shotCount;
                return {id:weapon,minVolley:w.baseDamageMin*hits,maxVolley:w.baseDamageMax*hits};
            });
            if(guns.length!==count)throw new Error('Incomplete weapons '+id);
            return {id,path:path.join(root,file),weaponCount:count,weapons:selected,
                meanNominalVolley:guns.reduce((s,w)=>s+(w.minVolley+w.maxVolley)/2,0),
                definition:'Single-target damage if every shot lands; not realized DPS or kill share'};
        });
        const hulls=actor.hulls.map(h=>{
            const item=source.hulls[h.hullId], body=read(item.path);
            return {id:h.hullId,path:item.path,sourceHullMin:scalar(body,'MaximumHullMin'),sourceHullMax:scalar(body,'MaximumHullMax'),
                candidateFields:overrides.get(item.path)?.values||null,weaponSlots:h.weaponSlots,
                componentMask:h.componentMask,slots:h.slots};
        });
        return {id:actor.id,path:actor.path,level:actor.level,role,scenarios,groups,hulls,
            healthCoverage:hulls.every(h=>h.candidateFields)?'CANDIDATE_PRESENT':'ROLE_HULL_REQUIRES_CALIBRATION'};
    });
    const byGuid = new Map(source.actors.map(a=>[a.guid,a]));
    const spawn = files.filter(p=>p.startsWith('Population/AllySpawnRules/') || p.startsWith('Galaxy/Stations/Population/'))
        .filter(p=>read(path.join(root,p)).includes('Data::AllySpawnRuleConfig')).map(relative=>{
        const file=path.join(root,relative),body=read(file);
        return {path:file,rows:body.split(/^  - galaxyLevel: /m).slice(1).map(block=>({
            level:Number(block.split('\n')[0]),onlineSeconds:Number(block.match(/spawnIntervalSeconds: ([0-9.]+)/)[1]),
            offlineHours:Number(block.match(/offlineSpawnIntervalHours: ([0-9.]+)/)[1]),
            entries:[...block.matchAll(/allyConfig: \{[^}]*guid: (\w+)[^}]*\}\s+minCount: (\d+)\s+maxCount: (\d+)/g)]
                .map(([,guid,min,max])=>{const a=byGuid.get(guid);if(!a)throw new Error('Unknown spawn actor');
                    return {actorId:a.id,min:Number(min),max:Number(max)};})
        }))};
    });
    function fieldReference(body,key) {
        const guid=body.match(new RegExp('^  '+key+': \\{[^}]*guid: (\\w+)','m'))?.[1];
        return guid?resolve(guid).file:null;
    }
    function populationReference(file) {
        if(!file)return null;
        const body=read(file),section=body.split('  allySpawnRules:')[1]?.split(/^  \w/m)[0]||'';
        return {path:file,allySpawnRules:[...section.matchAll(/guid: (\w+)/g)].map(([,guid])=>resolve(guid).file)};
    }
    const systems=files.filter(p=>p.startsWith('Galaxy/StarSystems/')).map(relative=>{
        const file=path.join(root,relative),body=read(file);
        return {path:file,id:body.match(/^  id: (.+)/m)?.[1],
            population:populationReference(fieldReference(body,'systemPopulationRule')),
            enemyPopulation:populationReference(fieldReference(body,'enemySystemPopulationRule')),
            station:fieldReference(body,'station')};
    });
    const stationPopulation=files.filter(p=>p.startsWith('Galaxy/Stations/Population/'))
        .filter(p=>read(path.join(root,p)).includes('  StationLevels:')).map(relative=>{
            const file=path.join(root,relative),body=read(file);
            return {path:file,levels:body.split(/^  - Level: /m).slice(1).map(block=>({level:Number(block.split('\n')[0]),
                allySpawnRules:[...block.matchAll(/guid: (\w+)/g)].map(([,guid])=>resolve(guid).file)}))};
        });
    const balanced=spawn.find(s=>s.path.endsWith('/ally_spawn_balanced_01.asset'));
    const rows=balanced.rows.map(row=>{
        const contributions=row.entries.map(entry=>{
            const a=allies.find(a=>a.id===entry.actorId);
            const scenario=a.scenarios.find(s=>s.scenario===10);
            const meanVolley=a.groups.reduce((s,g)=>s+g.meanNominalVolley,0)/a.groups.length;
            return {...entry,role:a.role,meanVolley,threatScenarioWeights:scenario?.weights||[]};
        });
        return {level:row.level,onlineSeconds:row.onlineSeconds,offlineHours:row.offlineHours,
            totalPopulationMin:contributions.reduce((s,a)=>s+a.min,0),totalPopulationMax:contributions.reduce((s,a)=>s+a.max,0),
            militaryAndRangerMin:contributions.filter(a=>[0,10].includes(a.role)).reduce((s,a)=>s+a.min,0),
            militaryAndRangerMax:contributions.filter(a=>[0,10].includes(a.role)).reduce((s,a)=>s+a.max,0),contributions};
    });
    const verification=guard();
    // Read git diff a628be05..HEAD: only development projectile diagnostics added.
    // Pin that reviewed version; any subsequent edit must be inspected again.
    const reviewedChanges = {'Assets/_Project/Scripts/Core/Services/Npc/SystemNpcCombatService.cs':
        '145c751fa3fccc81026f8668be58450f0a78a84468490b5943c9e2a17e25ef69'};
    const unreviewed=verification.changed.filter(x=>reviewedChanges[x.path]!==x.actual);
    if(unreviewed.length)throw new Error('Combat sources changed: '+unreviewed.map(x=>x.path).join(','));
    return {version:'campaign-inputs-v0.13',sourceHead:cp.execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim(),
        status:'STATIC_INTEGRATION_NOT_CAMPAIGN_SIMULATION',combatSourceFilesChecked:verification.checked.length,
        reviewedSourceChanges:verification.changed.map(x=>({...x,review:'Development diagnostic events; no damage formula change in inspected diff'})),
        frozenInputs:{player:'player_typical_profile_snapshot_v0_11.json',health:'trio_calibration_snapshot_v0_12.json',engines:'engine_speed_snapshot_v0_10.json'},
        allies,spawn,systems,stationPopulation,rows,roleHealthRows,proposedWeaponGroups:weaponGroupRows,
        proposedScalarAndEngineAssets:[...overrides.values()],sourceFiles:[...used].map(([path,sha256])=>({path,sha256})),
        constraints:['ECO-090: speed only from engine','No automatic 30% personal kill allocation',
            'Source scenario weights are not per-second action probabilities','No guaranteed receipt of dead allies loot',
            'Shared shield candidate applies to every compatible allied role; candidate ranger hull is also an NPC hull',
            '250 allied source weapon groups use 300 candidate weapon stats; only Ranger group compositions have prior proposals'],
        unresolved:['Other 40 allied role hulls have proportional candidates, not mixed-combat verification',
            'Need geography, action availability and transition matrix before converting behavior weights to participation',
            'Need actual allied arrival/engagement/death and player last-hit accounting',
            'Need campaign calendar, operating ledger, progression costs and VIP comparison']};
}
module.exports={calculate};
if(require.main===module){const result=calculate();fs.writeFileSync(path.join(__dirname,'campaign_inputs_snapshot_v0_13.json'),JSON.stringify(result,null,2)+'\n');
    console.log(JSON.stringify({version:result.version,head:result.sourceHead,allies:result.allies.length,
        groups:result.allies.reduce((s,a)=>s+a.groups.length,0),scenarios:result.allies.reduce((s,a)=>s+a.scenarios.length,0),
        spawnRules:result.spawn.length,candidateAssets:result.proposedScalarAndEngineAssets.length,
        rows:result.rows.map(({contributions,...row})=>row)}));}
