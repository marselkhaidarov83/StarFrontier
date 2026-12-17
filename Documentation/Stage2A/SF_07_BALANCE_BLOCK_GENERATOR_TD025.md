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

Validate: использует книги Block01 v1.77 и Block00 v1.00 из папки исходников. Отчёт Library/StarFrontierBalanceReports/*_Block01_Validate.txt. PASS при errors=0, mismatched_assets=0, matched_assets=1003. DIFF показывает старое и ожидаемое значение. Поля вне whitelist, цены и L0 не пересчитываются. Отчёт включает аудит миграции, но не подтверждает завершение миграции, runtime, сохранения или Android. Apply не выполнять до устранения применимых блокеров TD-025 (TD-006/007/016/017/024/026). Статусы production не изменены.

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

## 17.12.2026 — подготовка EditMode-проверок блоков 00–01

- `Assets/_Project/Scripts/Editor/Content/BalanceBlockAssetGenerator.cs` — окна выбора файлов и подтверждения отделены от выполнения Block01. Перед записью повторно проверяются SHA, книги и снимки ассетов. Изменение книги во время построения плана прерывает операцию.
- `Assets/_Project/Tests/EditMode/BalanceGenerator/BalanceBlockAssetGeneratorTests.cs` — набор `BalanceGeneratorEditMode` проверяет чтение XLSX, допуск формул в итоговой строке блока 00, ошибки диапазонов и ссылок, устаревший Dry Run, Validate, сохранение ID/GUID и защищённых значений, повторный Apply и откат при сбое после первой записи. Используются временные книги и ассеты.
- Формальный прогон Unity EditMode и сверка полного набора из 864 защищённых ассетов, 1003 целей и 240 строк Migration ещё предстоят. Эта запись описывает локальные изменения, статусы production и UA сохраняются.

Первый пользовательский EditMode-прогон 17.12.2026 в 11:44 МСК — 1500/1503, из них 12/14 тестов генератора. `Apply` остановился на сравнении защищённых полей. Тест отката подтвердил восстановление файлов, но в Unity остался изменённый несохранённый объект. Локально сравнение переведено на `SerializedProperty.contentHash` по путям свойств, а откат восстанавливает также значения загруженных объектов. Требуется повторный EditMode-прогон.

### Папка исходных книг

`Assets/Editor/StarFrontierBalanceSources/` — общий путь для Excel-источников инструмента. Поиск использует префиксы `STAR_FRONTIER_Block00_Assets_` и `STAR_FRONTIER_Block01_Assets_`. Версия определяется по листу «00 Пакет»: Block00 v1.00 и Block01 Assets v1.77. Если одной версии соответствуют несколько книг, генератор останавливается и перечисляет кандидатов. Block00 Validate использует книгу блока 00. Dry Run, Apply, Validate и Migration audit блока 01 используют обе книги. Отчёт показывает выбранные файлы.

### Окно генератора в Unity

Открывается через `STAR FRONTIER → Balance → Generator` в Edit Mode. Все рабочие команды находятся в окне `BalanceBlockAssetWindow` и вызывают `BalanceBlockAssetGenerator`.

1. «Проверить защищённые ассеты» запускает проверку блока 00.
2. «Предпросмотр изменений» строит план блока 01, проверяет ссылки миграции и выводит количество отличий.
3. «Применить изменения» использует существующие проверки актуального Dry Run и подтверждения записи. После выполнения окно показывает фактическое количество записанных ассетов.
4. «Сверить ассеты с Excel» сравнивает значения блока 01 с книгой.

Результат, источники и ошибки видны в окне. «Все строки» показывает подробности отчёта, а «Показать файл отчёта» открывает его расположение. Операции выполняются локально в Unity. В проектной папке источников подтверждены паспорта Block00 v1.00 и Block01 Assets v1.77. Реализация окна проверена по коду, запуск в Unity ещё не подтверждён.

### Игровые привязки блока 01

| Точка | Действие генератора |
|---|---|
| `Assets/_Project/Scenes/BootstrapScene.unity`, `BootstrapRoot / Bootstrapper` | Читает назначенный `newGameConfig`, проверяет целевые оружия и компоненты в `weapons` и `items`. Сцена и её .meta входят в отпечаток предпросмотра. |
| `Assets/_Project/Content/Configs/Game/newGameConfig_01.asset` | Переносит `RangerWeaponReward` и `TrainingTrophyWeapon` по таблице `Migration`. `NewGameFactory.CreateStarterWeaponIds` использует настроенную награду рейнджеров как запасное оружие. |
| `Assets/_Project/Content/Configs/Market/MarketProfiles/` | В списке `GalaxyLevels[].Equipment` оставляет существующую запись целевого ассета с её ценой и весом. Одиночную старую запись переносит с её параметрами, если целевой записи в этом уровне нет. Неоднозначные записи останавливают импорт. |
| `Assets/_Project/Scripts/Editor/Content/BalanceBlockAssetGenerator.GameBindings.cs` | Добавляет привязки в общий план Dry Run, резервную копию, запись, откат и последующую сверку. Количество файлов привязок выведено отдельно от 1003 конфигов баланса. |

Каталог `equipmentCatalog` в BootstrapScene используется для оценки и обратного выкупа уже существующих предметов. Старые ID остаются доступными для сохранений. Новые предложения строятся по обновлённым профилям рынка. Прогон игры со старым сохранением и проверка нового рынка остаются частью Unity-приёмки.

### Генератор блока 02

В том же окне доступны «Предпросмотр блока 02», «Применить блок 02» и «Сверить блок 02 с Excel». `BalanceBlockAssetGenerator.Block02.cs` читает пакет `Block02 Assets v1.00` и сверяет 397 путей с реестром книги. Источник помечен как кандидатный, поэтому запись требует явного подтверждения назначения этих чисел для Unity-проверки.

| Данные | Действие |
|---|---|
| Союзный спавн | Обновление существующих правил. Создание до 40 станционных `AllySpawnRuleConfig` с GUID Unity. Планетарная запись L1 сохраняется. |
| Поведение NPC | Запись строк `REPLACE_WEIGHTS` в `behaviorWeights`. Веса рейнджеров с `PRESERVE_OTHER_WEIGHTS` сохраняются. |
| Популяция | Привязка `StationLevels[].AllySpawnRules` для пяти типов станций. Проверка 51 существующей привязки системы и чистоты сектора 1 от врагов и вторжений. |
| Враги | `HOLD_RUNTIME` проверяется и перечисляется в отчёте. Параметры и связи сохраняются. |
| Топливо маршрутов | С 17.12.2026 операция `UPDATE_FUEL` переносит `Fuel_D1…Fuel_D10` в `RouteConfig.fuelByDevelopmentLevel`. Для 111 маршрутов проверяются ID и GUID обеих систем. Остальные поля, включая стартовые блокировки, защищены при записи. Старые книги с `HOLD_B08` продолжают проверяться без записи маршрутов. |
| Исследования | Справочные коэффициенты книги. |

Предпросмотр привязан к SHA, книгам и снимку проверенных файлов. Запись существующих ассетов и новых правил идёт в одной операции с резервной копией, проверкой GUID, сверкой после записи и откатом. Для ошибки записи станционной привязки предусмотрен тест удаления созданного правила и восстановления исходного конфига.

### Генератор блока 03

В окне генератора доступны «Предпросмотр блока 03», «Сформировать ассеты блока 03» и «Сверить блок 03 с Excel». `BalanceBlockAssetGenerator.Block03.cs` проверяет `Block03 Assets v1.00` и лист «08 System bindings» из блока 02.

- Сверяет SHA источника, реестр, пути, типы, ID, GUID и ссылки 14 существующих ассетов. Один набор ссылок сохраняется по `KEEP_EXISTING`. Остальные 13 ассетов имеют `HOLD_RUNTIME` или `HOLD_BINDING_AUDIT`.
- Проверяет модели трёх фракций и уровней 2–10, распределение 45 составов групп методом наибольших остатков, 47 строк расписания и 500 строк прочности станций.
- Проверяет привязки всех 51 систем и отсутствие вражеского спавна и вторжений в пяти системах сектора 1 по конфигам. Использует фактический набор из трёх фракционных правил вторжения и трёх правил гарнизона.

`BalanceBlockAssetGenerator.Block03Package.cs` формирует типизированный `Assets/_Project/Content/Configs/Combat/block03_war_balance_01.asset` после успешного предпросмотра. Пакет связывает модель с существующими конфигами и хранит 47 строк расписания, 312 строк групп, 45 точных составов, 78 строк гарнизонов и 500 строк прочности станций. Для обновления пакета сохраняется резервная копия и его существующий GUID.

Пометки HOLD действуют на старые игровые конфиги. Сформированный пакет предназначен для подключения планировщика, спавна и станций в отдельных задачах. Импорт исторических цен из HOLD_B04 в пакет не входит.

### Генераторы блоков 04–07

В меню `STAR FRONTIER → Balance → Generator` выбрать вкладку блока и выполнить «Предпросмотр», «Сформировать ассеты», «Сверить с Excel». `BalanceBlockAssetGenerator.Productive.cs` собирает `ProductiveBalanceBlockConfig` с ключами строк, значениями Excel и ссылками на подтверждённые цели. Данные модели и таблицы аудита хранятся с явным назначением.

| Блок | Пакет | Содержимое |
|---|---|---|
| 04 | `Market/block04_economy_balance_01.asset` | Цены и ремонт, платежи станций, исследования, секторы, товары, нормы дохода, лут и износ. |
| 05 | `Mission/block05_mission_balance_01.asset` | Коэффициенты и награды миссий по уровням, исследования и требования к интеграции. Точка подключения берётся из `Bootstrapper.missionGameplay`. |
| 06 | `Research/block06_research_station_balance_01.asset` | Платежи, популяция и восстановление станций, цены, длительность, эффекты и зависимости исследований. Точка подключения берётся из `Bootstrapper.researchTree`. |
| 07 | `Game/block07_new_game_balance_01.asset` | Старт игрока, учебное оборудование, расчёт финансирования, награды и учебная цена продовольствия. Точка подключения берётся из `Bootstrapper.newGameConfig`. |

Пути указаны относительно `Assets/_Project/Content/Configs`. Для формул генератор читает сохранённые результаты только из перечисленных колонок и требует числовой кэш. Строки с точными `assetPath` и `id` проверяются по существующим Unity-ассетам. Узлы исследований без подтверждённых ID и товары без проверенного ItemConfig остаются в пакете со своими ключами модели. Общая запись пакетов 03–07 сохраняет GUID, повторно сверяет сериализованные данные с источником и откатывает запись при ошибке.
