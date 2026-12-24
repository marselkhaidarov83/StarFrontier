# SF_07 — подтверждённые точки TD-025

## Комплект исходников 00–07 от 18.12.2026

Книги 00–02 и 04–06 сохраняют прежнюю структуру. Для обновлённых книг 03 и 07 добавлены следующие привязки предпросмотра, применения и сверки.

| Блок | Источник | Поля |
|---|---|---|
| 03 | `B03 01 Параметры`, `B03 03 Состав`, `B03 03b Группы` | Сводные размеры и доли сверяются с таблицами ассетов. Точные составы групп берутся из `B03 03b Группы`. В каждом уровне `EnemySpawnRuleConfig` сохраняются `offlineSpawnIntervalSeconds` и `spawnQuotaPer45Minutes`. |
| 03 | `InvasionScheduleConfig`, `04 Правила войны` | Импортируется задержка захвата. Генератор использует `GalaxyConfig` из `BootstrapScene` и выставляет защиту от войны для сектора 1, стартующего союзным. Для секторов 2–10 источник не задаёт стартового владельца. |
| 07 | `B07 Комплектация` | В `NewGameConfig.OpeningEquipment` сохраняются девять строк с ценой, количеством на старте и после E08, а также стоимостью полного ремонта. Строка «ИТОГО» остаётся итогом книги. |

Новые поля гарнизона и учебной комплектации доступны для дальнейшего подключения к игровой логике. Сверка книг выполнена локально. Прогон Unity ещё не подтверждён.

### Дополнительные параметры из книг ГА

Лист «Параметры для ассетов» хранит одну строку на параметр с ключом, типом и точным значением. Предпросмотр, запись и сверка включают эти поля. Существующий импорт типизированных игровых полей выполняется одновременно.

| Блок | Существующий конфиг | Поле | Строк |
|---|---|---|---:|
| 02 | `GalaxyConfig` | `PopulationModelParameters` | 607 |
| 04 | `GalaxyConfig` | `EconomyModelParameters` | 195 |
| 05 | `MissionGameplayConfig` | `MissionModelParameters` | 80 |
| 06 | `ResearchTreeConfig` | `ResearchModelParameters` | 1057 |
| 07 | `NewGameConfig` | `OpeningModelParameters` | 120 |

Блок 00 допускает обновление двух массивов модели в `galaxyConfig_01.asset`. Проверки остальных полей, ссылок и метаданных выполняются по прежнему контракту. Запись дополнительных параметров обновляет существующие ассеты. Сохранённые в этих массивах значения доступны для последующего подключения к игровой логике.

### Привязка параметров к профильным конфигам

- Блок 02 пишет обычный спавн фракций в `EnemySpawnRuleConfig.normalLevelEntries`. Уровень L1 не содержит врагов. Блок 03 продолжает писать гарнизон в `levelEntries`.
- Блок 04 читает `MarketGoods.item_id` и записывает параметры каждого товара в соответствующий `ItemConfig`. Правила износа, множители ресурса по уровням и вероятности лута хранятся в отдельных полях `GalaxyConfig`.
- Блок 05 записывает коэффициенты груза, VIP-наград и доли лута в поля `MissionGameplayConfig`.
- Блок 06 сохраняет числовой эффект и зависимость модели в соответствующем `ResearchNodeLevel`.
- Блок 07 привязывает лазер к действующей награде, а корпус, двигатель и бак к однозначным кандидатам L1 из стартового комплекта. При отсутствии точного ID либо шага выдачи сверка указывает строку `TutorialEquipment`.

Все перечисленные операции обновляют имеющиеся игровые ассеты. Новые поля остаются данными для последующего подключения к игровым системам.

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

Блок 03 записывает данные напрямую в 12 существующих ассетов: расписание, три фракционных правила групп, три правила гарнизона и пять типов станций. «Сверить с Excel» сравнивает эти игровые поля. При записи ГА делает резервную копию и проверяет GUID.

Расписание выбирает период и лимит по числу союзных систем в открытых секторах, исключая защищённые системы. Составы групп берутся из точной таблицы для каждого размера. Прочность станции выбирается по уровню галактики и уровню станции. Саморемонт, набор ссылок вторжений и общий профиль `enemy_group_spawn_balanced_01` сохраняются. Квота пополнения за 45 минут и офлайн-пополнение гарнизона остаются отдельными игровыми задачами.

### Генераторы блоков 04–07

В меню `STAR FRONTIER → Balance → Generator` выбрать вкладку блока и выполнить «Предпросмотр», «Сформировать ассеты», «Сверить с Excel». Блоки 04–07 строят планы для существующих конфигов, фиксируют снимок исходников при предпросмотре и повторно сравнивают игровые поля после записи. Сверка оценивает поля, поддержанные импортом. Отдельные строки отчёта перечисляют данные за рамками записи.

| Блок | Рабочие ассеты | Данные |
|---|---|---|
| 04 | Существующие корпуса, оружие, оборудование, товар топлива, сектора из `Bootstrapper.galaxyConfig` и привязанные станционные тарифы | Цены покупки, продажи и полного ремонта, цена топлива, цены карт, стоимость восстановления станций и улучшений L2–L10. Длительности станционных операций и цены L0 сохраняются. |
| 05 | `Mission/MissionTemplates/mission_gameplay_01.asset` через `Bootstrapper.missionGameplay` | Таблица наград L1–L10 для новых миссий и бонус исследования «Вознаграждение» к доставке и разведке. Для защиты и освобождения таблица применяется к личным убийствам по уровню врага. |
| 06 | Существующие `Research/research_branch_*.asset` | Обновляет 57 узлов в пяти ветках дерева `Bootstrapper.researchTree`. Применяет стартовые уровни, цены и длительности; девять новых узлов получают стабильные ID 109–117. |
| 07 | `Game/newGameConfig_01.asset` через `Bootstrapper.newGameConfig` и привязанный шаблон первой доставки | Начальные кредиты, алмазы, топливо и прочность, награды E02/E03/E08 и учебная цена продовольствия. Награда E08 выдаётся на переходе из финального инструктажа в завершённое обучение. |

Пути указаны относительно `Assets/_Project/Content/Configs`. Для формул генератор читает сохранённые результаты только из перечисленных колонок и требует числовой кэш. Строки с точными `assetPath` и `id` проверяются по существующим Unity-ассетам. Пакеты 03, 04, 05 и 07 удалены из проекта. ГА их больше не создаёт.

Блок 06 сопоставляет строки с действующими узлами по ветке и `source_id`, а для девяти строк с пустым `source_id` использует явное соответствие по ветке и названию. Перед записью проверяет структуру дерева и диапазоны уровней. «Сверить с Excel» сравнивает непосредственно пять игровых веток. При применении используется общий механизм резервного копирования и отката плана; GUID веток и ссылки дерева сохраняются. Модельные эффекты девяти новых узлов записываются в данные уровней. Их игровые потребители, станционные таблицы и VIP остаются отдельными задачами интеграции.

## 22.12.2026 — радары и профили сканеров блока 01

Проверена локальная рабочая копия `stage-2a-prereliz`. Её базовый коммит `753920213e999d413d1e8722e6ee65b180c25133` совпадает с коммитом ветки на GitHub. В рабочей копии есть дополнительные изменения.

| Точка | Подтверждённое поведение и предмет доработки |
|---|---|
| `Assets/_Project/Scripts/Data/Configs/Ship/ShipEquipmentConfig.cs`, `Assets/_Project/Scripts/Core/Services/Ship/PlayerRadarRules.cs` | Новые экземпляры получают целочисленную дальность между `RadarRangeMin` и `RadarRangeMax`. Правила игрока возвращают дальность исправного экземпляра. `SystemRadarOverlay2A`, `PlayerAttackService` и `MissionService.GetReconRadarRange` используют этот источник. |
| `Assets/_Project/Scripts/Data/Domain/Npc/SystemNpcWeaponRuntimeState.cs` | `GetComponentStats` повторно рассчитывает характеристики только при отсутствии `ComponentStats`. Для уже сохранённых радаров требуется обновление дальности с сохранением идентификатора, прочности и прочих характеристик экземпляра. |
| `Assets/_Project/Scripts/Core/Services/Npc/SystemNpcCombatService.cs` | `TryFindPlayerTarget` проверяет доступность игрока в системе. `FindNearestNpcTarget` выбирает ближайшего доступного НПС. Эти пути выбора цели не фильтруют дистанцию по установленному радару стрелка. |
| `Assets/_Project/Scripts/Presentation/HUD/SystemSelectedTargetInfoHud2A.cs` | `RefreshNpc` и `RefreshEnemy` используют уровень из `PlayerRadarRules.ScannerLevel` и проверяют обнаружение радаром. При исправном сканере корпус и щит выводятся уже с L1, остальные поля управляются порогами в коде. Требуется отдельный профиль набора полей, ссылка из конфигурации сканера и вывод по профилю. |
| `Assets/_Project/Scripts/Presentation/Hangar/HangarScreenController.cs` | `ComponentInfo` показывает `ScannerRange`. Карточки рынка используют тот же метод через `MarketScreenModel2A`. Сканер должен показывать возможности профиля. Устаревший радиус сканера также присутствует в конфигурации, расчёте экземпляра, проверках и входных полях генератора. |
| `Assets/_Project/Scripts/Editor/Content/BalanceBlockAssetGenerator.cs` | Генератор принимает `RadarRangeMin/Max` и `ScannerRangeMin/Max`; отдельного типа профиля сканера и ссылки на него в контракте нет. После доработки контракта предусмотрена одна операция генерации и сверки для 40 радаров, 40 сканеров и 10 профилей. Для нового диапазона целевые крайние значения радара составляют 135–270 ед. на L1 и 540–1080 ед. на L10. |

Проверка выполнена по коду и сериализованным данным. Unity и автотесты в рамках аудита не запускались.
