"""Read Unity text assets into a calculation snapshot. Does not mutate game assets.

Only the documented fields below are parsed. This is not a general YAML parser.
It uses Python's standard library and fails on unresolved actor references.
"""
import hashlib
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
CONFIGS = ROOT / 'Assets/_Project/Content/Configs'
DESTINATION = Path(__file__).with_name('loot_source_snapshot_v0_3.json')


def scalar(text, key, default=None, indent=2):
    match = re.search(r'^' + ' ' * indent + re.escape(key) + r':\s*([^\n]*)$', text, re.M)
    if not match:
        return default
    value = match.group(1).strip()
    if value.startswith('"'):
        try:
            return json.loads(value)
        except ValueError:
            return value.strip('"')
    if value.startswith("'"):
        return value[1:-1].replace("''", "'")
    if re.fullmatch(r'-?\d+', value):
        return int(value)
    if re.fullmatch(r'-?\d+\.\d+', value):
        return float(value)
    return value


def section(text, key, indent=2):
    match = re.search(r'^' + ' ' * indent + re.escape(key) + r':([^\n]*)\n', text, re.M)
    if not match:
        return ''
    rest = text[match.end():]
    stop = re.search(r'^' + ' ' * indent + r'[A-Za-z_]\w*:', rest, re.M)
    return match.group(1) + '\n' + rest[:stop.start() if stop else len(rest)]


def guids(text):
    return re.findall(r'guid:\s*([0-9a-f]{32})', text)


def extract():
    by_guid = {}
    by_id = {}
    for path in sorted(CONFIGS.rglob('*.asset')):
        text = path.read_text()
        identity = scalar(text, 'id')
        if not isinstance(identity, str) or not identity:
            continue
        meta = Path(str(path) + '.meta')
        guid = guids(meta.read_text())[0] if meta.exists() else None
        record = {
            'id': identity, 'guid': guid, 'path': str(path.relative_to(ROOT)), 'text': text,
            'sha256': hashlib.sha256(text.encode()).hexdigest(),
        }
        by_id[identity] = record
        if guid:
            by_guid[guid] = record

    def resolve(guid):
        if guid not in by_guid:
            raise ValueError('Unresolved config GUID ' + guid)
        return by_guid[guid]['id']

    def reference(text, key, indent=2):
        refs = guids(section(text, key, indent))
        return resolve(refs[0]) if refs else None

    equipment = {}
    hulls = {}
    hull_groups = {}
    component_groups = {}
    weapon_groups = {}
    tables = {}
    actors = []
    invasion_groups = []
    for identity, source in by_id.items():
        text = source['text']
        common = {key: source[key] for key in ('id', 'guid', 'path', 'sha256')}
        if 'Data::EnemyInvasionGroupSpawnRuleConfig' in text:
            for block in re.split(r'^  - galaxyLevel: ', section(text, 'levelEntries'), flags=re.M)[1:]:
                level = int(block.splitlines()[0])
                for group in re.split(r'^    - weight: ', block, flags=re.M)[1:]:
                    entries = []
                    for guid, minimum, maximum in re.findall(
                        r'enemyConfig: \{[^}]*guid: ([a-f0-9]+)[^}]*\}\s+minCount: (\d+)\s+maxCount: (\d+)', group):
                        enemy = by_guid[guid]
                        entries.append({'actorId': enemy['id'], 'level': scalar(enemy['text'], 'level'),
                                        'minimum': int(minimum), 'maximum': int(maximum)})
                    invasion_groups.append({'ruleId': identity, 'galaxyLevel': level,
                        'faction': scalar(group, 'faction', -1, 6), 'entries': entries})
        if scalar(text, 'baseDamageMin') is not None:
            equipment[identity] = {
                **common, 'kind': 'weapon',
                'level': scalar(text, 'level', scalar(text, 'Level', scalar(text, 'marketDevelopmentLevel', 0))),
                'cargoMin': scalar(text, 'cargoSizeMin', 1), 'cargoMax': scalar(text, 'cargoSizeMax', 1),
                'maximumDurability': scalar(text, 'maximumDurability', 100),
                'basePrice': scalar(text, 'basePrice', 0), 'enemyOnly': scalar(text, 'enemyOnly', 0),
                'grabberStrengthMin': scalar(text, 'GrabberStrengthMin', 0),
                'grabberStrengthMax': scalar(text, 'GrabberStrengthMax', 0),
            }
        if scalar(text, 'RepairPerCycleMin') is not None:
            equipment[identity] = {
                **common, 'kind': 'component', 'level': scalar(text, 'Level', 0),
                'slot': scalar(text, 'Slot', 0),
                'grabberStrengthMin': scalar(text, 'GrabberStrengthMin', 0),
                'grabberStrengthMax': scalar(text, 'GrabberStrengthMax', 0),
                'cargoMin': scalar(text, 'CargoSizeMin', 1), 'cargoMax': scalar(text, 'CargoSizeMax', 1),
                'maximumDurability': scalar(text, 'MaximumDurability', 100),
                'basePrice': scalar(text, 'basePrice', 0), 'enemyOnly': scalar(text, 'enemyOnly', 0),
            }
        if scalar(text, 'MaximumHullMin') is not None:
            hulls[identity] = {
                **common, 'componentMask': scalar(text, 'AvailableComponentSlots', 0),
                'weaponSlots': scalar(text, 'WeaponSlotCount', 0),
                'cargoMin': scalar(text, 'CargoCapacityMin', 0),
                'cargoMax': scalar(text, 'CargoCapacityMax', 0),
            }
        if re.search(r'^  hullConfigs:', text, re.M):
            hull_groups[identity] = [resolve(guid) for guid in guids(section(text, 'hullConfigs'))]
        if re.search(r'^  slotGroups:', text, re.M):
            entries = re.split(r'^  - Slot: ', section(text, 'slotGroups'), flags=re.M)[1:]
            component_groups[identity] = [
                {'slot': int(entry.splitlines()[0]), 'equipment': [resolve(guid) for guid in guids(entry)]}
                for entry in entries
            ]
        if scalar(text, 'weaponCount') is not None:
            weapon_groups[identity] = {
                'count': scalar(text, 'weaponCount'),
                'weapons': [resolve(guid) for guid in guids(section(text, 'weaponConfigs'))],
            }
        if re.search(r'^  Rules:', text, re.M):
            initial = section(text, 'InitialCargo')
            batches = re.split(r'^  - Item:', initial, flags=re.M)[1:]
            cargo = []
            for batch in batches:
                refs = guids(batch)
                match = re.search(r'^    Quantity: (\d+)', batch, re.M)
                if refs and match:
                    item = by_guid[refs[0]]
                    cargo.append({'itemId': item['id'], 'quantity': int(match.group(1)),
                                  'unitMass': scalar(item['text'], 'cargoSize', 1),
                                  'basePrice': scalar(item['text'], 'basePrice', 0)})
            rules = []
            for block in re.split(r'^  - DamageThresholdPercent: ', section(text, 'Rules'), flags=re.M)[1:]:
                threshold = int(block.splitlines()[0])
                installed = [
                    {'isComponent': int(component) == 1, 'slot': int(slot), 'chance': float(chance) / 100}
                    for component, slot, chance in re.findall(
                        r'- IsComponent: (\d+)\s+SlotIndex: (\d+)\s+ChancePercent: ([\d.]+)', block)
                ]
                cargo_chances = [{'batchNumber': int(number), 'chance': float(chance) / 100}
                                 for number, chance in re.findall(
                                     r'- BatchNumber: (\d+)\s+ChancePercent: ([\d.]+)', block)]
                generated = []
                for entry in re.split(r'^    - Kind: ', block, flags=re.M)[1:]:
                    kind = int(entry.splitlines()[0])
                    generated.append({
                        'kind': kind,
                        'low': scalar(entry, 'MinAmount', 0, 6),
                        'high': scalar(entry, 'MaxAmount', 0, 6),
                        'chance': scalar(entry, 'ChancePercent', 0, 6) / 100,
                        'itemId': reference(entry, 'Item', 6),
                        'equipmentId': reference(entry, 'EquipmentConfig', 6),
                    })
                rules.append({'threshold': threshold, 'equipment': installed,
                              'cargoBatches': cargo_chances, 'generated': generated})
            tables[identity] = {**common, 'initialCargo': cargo,
                                'initialEquipmentDurability': scalar(text, 'initialEquipmentDurability', -1),
                                'rules': rules}
        loot = reference(text, 'lootTable')
        hull = reference(text, 'hullGroup')
        components = reference(text, 'equipmentGroup')
        if loot and hull and components:
            level = scalar(text, 'level', scalar(text, 'Level', 0))
            if level > 0:
                actors.append({**common, 'level': level, 'enemy': identity.startswith('enemy_'),
                               'lootTable': loot, 'hullGroup': hull, 'equipmentGroup': components,
                               'weaponGroups': [resolve(guid) for guid in guids(section(text, 'weaponGroups'))]})

    for actor in actors:
        if actor['lootTable'] not in tables or actor['hullGroup'] not in hull_groups or actor['equipmentGroup'] not in component_groups:
            raise ValueError('Incomplete actor graph ' + actor['id'])
        actor['hulls'] = []
        for hull_id in hull_groups[actor['hullGroup']]:
            hull = hulls[hull_id]
            slots = [slot for slot in component_groups[actor['equipmentGroup']]
                     if hull['componentMask'] & (1 << slot['slot'])]
            actor['hulls'].append({'hullId': hull_id, 'componentMask': hull['componentMask'],
                                   'weaponSlots': hull['weaponSlots'], 'slots': slots,
                                   'cargoMin': hull['cargoMin'], 'cargoMax': hull['cargoMax']})
    market_prices = {}
    price_sources = [ROOT / 'Assets/_Project/Scenes/BootstrapScene.unity']
    price_sources.extend((CONFIGS / 'Market/MarketProfiles').glob('*.asset'))
    for path in price_sources:
        for block in re.split(r'^\s*- Weapon: ', path.read_text(), flags=re.M)[1:]:
            price = re.search(r'^\s+NewPrice: (\d+)', block, re.M)
            references = guids(block.split('Allied:')[0])
            if price and references:
                identity = resolve(references[0])
                market_prices.setdefault(identity, []).append({
                    'source': str(path.relative_to(ROOT)), 'newPrice': int(price.group(1)),
                })
    items = {identity: {key: record[key] for key in ('id', 'guid', 'path', 'sha256')} | {
        'basePrice': scalar(record['text'], 'basePrice', 0),
        'cargoSize': scalar(record['text'], 'cargoSize', 0)}
        for identity, record in by_id.items()
        if scalar(record['text'], 'itemCategory') is not None and identity not in equipment}
    return {
        'version': 'loot-source-v0.3', 'sourceHead': subprocess.check_output(
            ['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip(),
        'sourceStatus': 'STATIC_READ_ONLY', 'actors': actors,
        'equipment': equipment, 'tables': tables, 'weaponGroups': weapon_groups,
        'marketPrices': market_prices, 'items': items, 'invasionGroups': invasion_groups, 'hulls': hulls,
        'activeInvasionRuleIds': [resolve(guid) for guid in guids(section(
            by_id['invasion_spawn_rules_01']['text'], 'entries'))],
        'hullDropSupported': False,
        'missingMechanics': ['Hull drops are not represented in NpcLootTableConfig or NpcLootProcessor'],
    }


if __name__ == '__main__':
    snapshot = extract()
    DESTINATION.write_text(json.dumps(snapshot, ensure_ascii=False, indent=2) + '\n')
    print(json.dumps({'actors': len(snapshot['actors']), 'enemies': sum(a['enemy'] for a in snapshot['actors']),
                      'tables': len(snapshot['tables']), 'equipment': len(snapshot['equipment']),
                      'destination': str(DESTINATION.relative_to(ROOT))}))
