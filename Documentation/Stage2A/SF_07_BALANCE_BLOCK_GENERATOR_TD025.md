# SF_07 — подтверждённые точки TD-025

GitHub: `stage-2a-prereliz` @ `c3eddf8b28218a5da32412ab5ab2b42eab2161cd`, проверено содержимое файлов. Это дополнение к SF_07, а не изменение production-статусов.

| Путь | Контракт |
|---|---|
| `Assets/_Project/Scripts/Data/Configs/BaseConfig.cs` | `Id` читает private serialized `id` |
| `Assets/_Project/Scripts/Data/Configs/Market/HullConfig.cs` | `Level`, `MaximumHullMin/Max`, `TurnRadius`, `WeaponSlotCount`, `AvailableComponentSlots`, `CargoCapacityMin/Max`; сохранение VisualSize и ссылок Hull/EnemyHull |
| `Assets/_Project/Scripts/Data/Configs/Ship/ShipEquipmentConfig.cs` | `Level`, `Slot`, числовые диапазоны; `ShipComponentSlot` 0–6, маска `1 << ordinal`; `EnemyOnly` |
| `Assets/_Project/Scripts/Data/Configs/Market/ItemConfig.cs` | наследуемые `cargoSize`, `basePrice` (цена вне whitelist) |
| `Assets/_Project/Scripts/Data/Configs/Weapon/WeaponConfig.cs` | `level`, `baseDamageMin/Max`, `rangeMin/Max`, `cargoSizeMin/Max`, `maximumDurability`, `usesAmmo`, `maxAmmoChargesMin/Max`; `OnValidate` и `IsMissile()` |
| `Assets/_Project/Scripts/Data/Configs/Ship/EquipmentGroupConfig.cs` | `Level`, `slotGroups`, `EquipmentSlotGroup.Slot`, `EquipmentSlotGroup.Equipment`, `PickComponents(allowed)` фильтрует маску корпуса |
| `Assets/_Project/Scripts/Data/Configs/Weapon/WeaponGroupConfig.cs` | `enemyFaction` (0/10/20/30), `weaponCount`, `weaponConfigs` |
| `Assets/_Project/Scripts/Editor/Content/WeaponGroupConfigAssetGenerator.cs` | существующий CSV-инструмент; отдельное меню; не вызывается из TD-025 |

Новая точка: `Assets/_Project/Scripts/Editor/Content/BalanceBlockAssetGenerator.cs`, Editor-only статический класс, пять независимых MenuItem. Не требует изменения Bootstrapper, сцен, prefab, ServiceRegistry. GitHub: `stage-2a-prereliz` @ `4fbedb5554d19c1f7ed64481de8ff18ec751ebc3` (скрипт), `c7e15f81198da7ed628d8d7345f2a7774fc57870` (.meta). Формальный QA, компиляция Unity и UA не подтверждены.

## v1.1 — 10.12.2026

Unity: STAR FRONTIER / Balance.

| Команда | Действие |
|---|---|
| Block 00 / Validate existing assets | Проверка защищённых 864 ассетов, без записи. |
| Block 01 / Dry Run | Проверка входных данных и план изменений для 1003 целевых ассетов; разрешение Apply только при успешном Dry Run с идентичным fingerprint. |
| Block 01 / Apply asset changes | Обновление существующих ассетов по whitelist после проверок и явных подтверждений; резервная копия, откат при ошибке. |
| Block 01 / Validate | Проверка фактических сериализованных значений против Excel; любое отличие разрешённых полей/ссылок — ошибка. Не записывает ассеты и не изменяет разрешение Dry Run. |
| Block 01 / Migration audit | Read-only аудит 240 соответствий. Ссылки не переписываются, ассеты не удаляются. |

Validate: выбрать Block01 v1.77, затем Block00 v1.00. Отчёт Library/StarFrontierBalanceReports/*_Block01_Validate.txt. PASS при errors=0, mismatched_assets=0, matched_assets=1003. DIFF показывает старое и ожидаемое значение. Поля вне whitelist, цены и L0 не пересчитываются. Отчёт включает аудит миграции, но не подтверждает завершение миграции, runtime, сохранения или Android. Apply не выполнять до устранения применимых блокеров TD-025 (TD-006/007/016/017/024/026). Статусы production не изменены.

## v1.4 — 11.12.2026

Dry Run @ `cbe4b5bfd28cc3f0a7eb8ceff9f373fbb299e8fd`: Block00 864/864, errors=0; Block01 errors=100 (50 missing plural Ancients group paths + 50 singular ancient weapon owner mismatches). Migration audit 240 mappings, 7198 reference/dependency candidates, protected candidates=0; no remap/delete.

`ResolveAncientsGroupPath` explicitly maps only the 50 Block01 v1.77 `weapon_group_enemy_ancients_L01..L10_01..05` entries to existing `weapon_group_enemy_ancient_...` IDs and paths under `WeaponGroups/Enemy/Ancients/`. It rejects ambiguous names, incorrect owner/faction, missing objects and wrong IDs; standard type/GUID/protected path checks remain. `SOURCE_ALIAS` documents every mapping. `Owner` recognizes singular weapon/group prefixes as ancients. No actual asset creation, rename, ID or GUID changes; Excel values unchanged. Code @ `978da122a7e873092eb66d88999eb4c265cb7d69`; new Dry Run required. Unity execution not yet verified. TD-025 prerequisite gate unchanged.

## 11.12.2026 — prerequisite audit

Evidence: owner Unity Dry Run report `20261211_143043_572_Block01_DryRun.txt` @ `d7f58e4339cc56b3baf2df794505e52e90147b9e`: errors=0, create=0, planned_update=909, unchanged=94, missing=0, migration=240; Block00=864, errors=0; migration candidates=7198, protected candidates=0. Dry Run does not authorize runtime readiness.

- TD-006: `Assets/_Project/Scripts/Tools/Validation/Validators/NpcLoadoutGroupValidator.cs` previously required enemy ? 1 : 3. Fixed to exactly one candidate per populated slot @ `e61a71cb35a8e7762bb6e611299d8496ed3df547`; used by AllyConfigValidator and EnemyConfigValidator in the same folder. Until Apply, existing three-variant groups can fail the new rule. Unity validation not rerun.
- TD-024: `Assets/_Project/Scripts/Data/Configs/Ship/EquipmentGroupConfig.cs` PickComponents filters by allowed hull slot mask and selects one candidate per slot; `Assets/_Project/Scripts/Core/Services/Npc/SystemNpcRuntimeFactory.cs` AddRandomEnemyWeaponGroup/AddRandomAllyWeaponGroup cap weapon lists to allowed slots. Dry Run validated target counts; actual runtime/loot/cargo fit not verified.
- TD-009/010/016: `Assets/_Project/Scripts/Core/Services/Mission/MissionService.cs` ObserveReconTargets/GetReconRadarRange (569–642) require a functional scanner and radar and use rolled RadarRange, not ScannerRange. This removes the old range dependency in the examined recon service only; other consumers, UI and complete tutorial behavior remain unverified. Block01 zeros ScannerRangeMin/Max for 40 configs.
- TD-007/017: `Assets/_Project/Scripts/Core/Services/Game/NewGameFactory.cs` CreateStarterWeaponIds retains fallback weapon_common_pulse_bronze_L01_01 (line 201). Audit identifies legacy references in 10 market profiles, newGameConfig_01.asset, BootstrapScene.unity, other configs and historical CSV/test files. `Assets/_Project/Content/Configs/Market/MarketProfiles/mMarketProfile_frontier_01.asset` contains distinct advanced/expedition/industrial L1 engine GUID entries (lines 116–127); naive remap would create repeated entries. Need separate migration/dedup policy, price/weight preservation and save migration. Do not delete old assets or change protected Block00. Runtime and save migration not completed.
- TD-026: `SystemNpcRuntimeFactory.AddWeapon` rejects HasWeapon(npc, weaponConfig.Id); `Assets/_Project/Scripts/Editor/Content/WeaponGroupConfigAssetGenerator.cs` ResolveWeapons rejects duplicate IDs. Block01 v1.77 excludes the 50 repeat candidates; no duplicates in the accepted 400 groups, so this limitation is not a direct blocker for this package, but TD-026 remains open. Do not use legacy CSV generators to overwrite new groups.

Apply gate remains unchanged; do not confirm full prerequisite readiness on this evidence alone. New HEAD requires fresh Dry Run. No compilation or autotests run; no game assets or production statuses modified.
