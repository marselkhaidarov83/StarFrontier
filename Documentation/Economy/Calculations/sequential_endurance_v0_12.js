/* Same-level endurance: replay 1..6 encounters with carried hull/shield,
 * no repairs between targets. Projectile tails must also be survived.
 */
const fs=require('fs');const path=require('path');
const {buildCase,simulate}=require('./trio_events_v0_11');
const healthScales={1:1.1,2:1.02,3:.92};
function calculate(runs=100){
    const rows=[],examples=[];
    for(let level=1;level<=10;level++)for(const faction of['ai','ancient','infected']){
        const values=[];
        for(let run=0;run<runs;run++){
            const player=buildCase(level,faction,run+11000,{healthScales}).actors[0];
            const enemies=Array.from({length:6},(_,i)=>({...buildCase(level,faction,run*7+i+7000,
                {healthScales}).actors[3],id:i+1}));
            const distance=.5*Math.min(...[player,...enemies].flatMap(a=>a.guns.map(w=>w.rollBounds.range[0])));
            let safeKills=0,lastSuccessful=null,firstFailed=null;
            for(let count=1;count<=6;count++){
                const input={level,faction,run:run+11000,ranks:Array(count).fill(level),actors:[player,...enemies.slice(0,count)]};
                const out=simulate(input,{mode:'isolated',distanceOverride:distance,npcRollMode:'perAttack',trace:run===0});
                if(out.survived){safeKills=count;lastSuccessful=out;}
                else{firstFailed=out;break;}
            }
            values.push(safeKills);
            if(run===0)examples.push({level,faction,run,player,enemies,distance,safeKills,lastSuccessful,firstFailed});
        }
        const sorted=[...values].sort((a,b)=>a-b);
        const row={level,faction,runs,minimum:sorted[0],median:sorted[Math.floor((runs-1)/2)],maximum:sorted[runs-1],
            mean:values.reduce((s,x)=>s+x,0)/runs,distribution:values.reduce((s,x)=>(s[x]=(s[x]||0)+1,s),{}),
            censoredAtSix:values.filter(x=>x===6).length};rows.push(row);
    }
    return {version:'sequential-endurance-v0.12',numericalStatus:'ASSUMPTION',healthScales,runs,rows,examples,
        limitations:['Sequential isolated enemies, no maneuver simulation; fixed representative Silver player',
            'No resets between targets; all surviving persistent incoming shots must drain',
            'Safe count is first-failure stopping policy, not an optimal target/order or retreat policy',
            'Independent uniform NPC per-attack rolls approximate source distributions, not exact Unity seeds',
            'A value of six is right-censored; no claim that six is the true maximum']};
}
module.exports={calculate};
if(require.main===module){const r=calculate(Number(process.argv[2]||100));const{examples,...summary}=r;
    fs.writeFileSync(path.join(__dirname,'sequential_endurance_snapshot_v0_12.json'),JSON.stringify(summary,null,2)+'\n');
    fs.writeFileSync(path.join(__dirname,'sequential_endurance_examples_v0_12.json'),JSON.stringify(examples,null,2)+'\n');
    process.stdout.write(JSON.stringify(r.rows.map(x=>({level:x.level,faction:x.faction,min:x.minimum,median:x.median,max:x.maximum})))+'\n');}
