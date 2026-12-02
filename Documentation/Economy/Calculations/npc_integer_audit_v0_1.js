/*
 * Inverse calculation of integer hit damage at fixed existing shot counts.
 * Input snapshot contains 150 enemy weapon definitions, not changed game assets.
 * node Documentation/Economy/Calculations/npc_integer_audit_v0_1.js
 */
function fitFamily(items, targets, scale, tolerance) {
    let states = [{volley: 0, error: 0, path: []}];
    for (const item of [...items].sort((a, b) => a.level - b.level)) {
        // Explicit runtime semantics are supplied by newer input snapshots.
        // Preserve the earlier default so historical calculations stay reproducible.
        const hits = item.effectiveHits ?? (item.shotType === 4 ? 1 : item.shots);
        const target = targets[item.level - 1] * scale;
        const next = [];
        for (let twiceMean = 2; twiceMean <= Math.ceil(target * 3 / hits); twiceMean++) {
            const mean = twiceMean / 2;
            const volley = mean * hits;
            const relativeError = Math.abs(volley - target) / target;
            if (relativeError > tolerance) continue;
            let best = null;
            for (const previous of states) {
                if (previous.volley < volley && (!best || previous.error < best.error)) best = previous;
            }
            if (!best) continue;
            next.push({
                volley, error: best.error + relativeError * relativeError,
                path: [...best.path, {
                    level: item.level, id: item.id,
                    baseDamageMin: Math.floor(mean), baseDamageMax: Math.ceil(mean),
                    shotCount: item.shots, shotType: item.shotType,
                    ...(item.effectiveHits === undefined ? {} : {effectiveHits: hits}),
                    nominalVolley: volley, target, relativeError,
                }],
            });
        }
        states = next;
        if (!states.length) return null;
    }
    return states.sort((a, b) => a.error - b.error)[0];
}

function auditIntegerDamage(snapshot) {
    const families = new Map();
    for (const item of snapshot.weapons) {
        const level = Number(item.id.match(/_L(\d\d)_/)[1]);
        const key = item.id.replace(/_L\d\d_/, '_Lxx_');
        if (!families.has(key)) families.set(key, []);
        families.get(key).push({...item, level});
    }
    return [1, 2, 3].map(scale => {
        const fits = [];
        for (const [family, items] of families) {
            let fit = null;
            for (let percent = 0; percent <= 50; percent++) {
                const candidate = fitFamily(items, snapshot.targetNpcWeaponPower, scale, percent / 100);
                if (candidate) {
                    fit = {family, tolerancePercent: percent, ...candidate};
                    break;
                }
            }
            if (!fit) throw new Error('No candidate within the audited 50% envelope');
            fits.push(fit);
        }
        return {
            scale,
            maximumRequiredTolerancePercent: Math.max(...fits.map(row => row.tolerancePercent)),
            fits,
        };
    });
}
module.exports = {auditIntegerDamage, fitFamily};
if (require.main === module) {
    const snapshot = require('./npc_integer_audit_snapshot_v0_1.json');
    process.stdout.write(JSON.stringify(auditIntegerDamage(snapshot), null, 2) + '\n');
}
