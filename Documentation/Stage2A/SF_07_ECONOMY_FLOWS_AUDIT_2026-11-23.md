# SF_07 — карта поступлений и расходов экономики

Дата: 23.11.2026. Локальная ветка stage-2a-prereliz, HEAD 14595ebf109a905fb6f7e203900f074b5a886878. Проверка статическим чтением, без компиляции, тестов и запуска. Production-статусы не изменяются. Дополняет существующие SF_07 по рынку, станциям и модульности; не заменяет SF_03/SF_06.

Полный реестр потоков и связь с листами согласованного Excel: Documentation/Economy/SF_ECONOMY_FLOWS_AUDIT.md. Пути ниже относительно Assets/_Project/Scripts.

Актуализация после уточнения владельца: при том же HEAD локальная рабочая копия содержит новые изменения. MarketEconomyBalanceConfig и его ассет удалены; текущие услуги читают BasePrice товаров через LocationServicePrices. Нижняя запись прежнего глобального источника заменена актуальной. Эти изменения игровых исходников не выполнялись в рамках аудита. Номера строк регистраций ниже относятся к первоначальному снимку и после локальных правок могли сместиться.

| Назначение | Точный файл и точки |
|---|---|
| Генерация наград доставки, разведки и маршрутов | Core/Services/Mission/PlanetMissionOfferGenerator.cs: BuildMission; Core/Services/Mission/DeliveryMissionTargetSelector.cs: CalculateCredits |
| Боевой учёт личных уничтожений | Core/Services/Mission/MissionService.Gameplay.cs: RecordBattleProgress, ReevaluateGameplayMission; Data/Domain/Mission/MissionBattleRules.cs: Credits |
| Получение боевой награды на планете | Core/Services/Combat/GovernmentRewardService.cs: ClaimReward вызывает MissionService.CompleteMission, не выдаёт отдельную вторую награду |
| Изменение кошелька при сдаче миссии | Core/Services/Mission/MissionService.cs: CompleteMission; Core/Services/Mission/RewardService.cs: TryGrantMissionRewardCore, реестр уже выданных наград |
| Генерация предметной и денежной добычи | Core/Services/Npc/NpcLootProcessor.cs; Data/Configs/Npc/NpcLootTableConfig.cs |
| Сбор кредитов, алмазов и предметов игроком | Core/Services/Npc/SystemSpaceLootService.cs: TryCollectForPlayer; Core/Services/Economy/EconomyService.cs: AddCredits |
| Торговля обычными товарами | Core/Services/Market/PlanetMarketService.cs: Trade, CanTrade; Data/Runtime/MarketEconomyRules.cs: Price, TotalPrice |
| Покупка/продажа экземпляров оснащения | Core/Services/Market/PlanetMarketService.cs: TradeEquipment, EquipmentPrice, EquipmentBasePrice; Data/Runtime/MarketEconomyRules.cs: EquipmentSellPrice |
| Покупка/продажа корпуса | Core/Services/Market/PlanetMarketService.Hulls.cs: TradeHull, HullPrice |
| Заправка и расход топлива | Core/Services/Fuel/RefuelService.cs: Refuel, Consume; Core/Services/Travel/TravelService2A.cs; Core/Services/Fuel/RefuelCostProvider.cs |
| Платный ремонт корпуса | Core/Services/Repair/RepairService.cs: Repair |
| Платный ремонт выбранного/всего оснащения и складских предметов | Core/Services/Hangar/HangarService.Repair.cs: BuildRepairPlan, AddEquipmentRepair, TryRepair |
| Услуги станции как фасад | Core/Services/Station/StationFacilityService.cs вызывает существующие заправку, ремонт и рыночный контур; отдельное второе списание не вводится |
| Станционные операции и оплата | Core/Services/Station/StationService.cs: TryStartOperation; Core/Services/Station/StationResourcePaymentGateway.cs: TryPay; Data/Runtime/Galaxy/StationPaymentRules.cs: TrySpend; Data/Runtime/Galaxy/StationLifecycleRules.cs: Construction/Upgrade/Recovery |
| Оплата этапа исследования | Core/Services/Research/ResearchService.cs: TryStart; Data/Runtime/Research/ResearchRules.cs: TryQuote отклоняет пустые PaymentOptions; используется тот же IStationPaymentGateway |
| Стартовый баланс и debug-исключение | Core/Services/Game/NewGameFactory.cs: CreatePlayerProfile, IsMobileTestMode |
| Цены услуг из товаров | Core/Services/Market/LocationServicePrices.cs: Price читает ItemConfig.BasePrice по ID; FuelItemId, HullRepairItemId, WeaponRepairItemId, ComponentRepairItemId. Используется RefuelService, RepairService и HangarService.Repair |
| Оценки оснащения и корпусов для рынка/выкупа | Core/Services/Config/IConfigService.cs и ConfigService.cs: EquipmentCatalog/HullCatalog. Каталоги передаются из списков Core/Bootstrap/Bootstrapper.cs. PlanetMarketService берёт NewPrice позиции/правила, затем MarketEconomyRules.EquipmentSellPrice учитывает прочность с минимумом 1 кредит, без прежнего глобального процента |

Регистрации проверены в Core/Bootstrap/Bootstrapper.cs: IStationPaymentGateway и IStationService — строки 316–317; IPlanetMarketService и IEconomyService — 337–340; IRefuelService — 342; IRepairService и IRewardService — 354–355; IResearchService с общим шлюзом оплаты — 372–374. Это номера строк текущего локального снимка, не обещание неизменности после будущих правок.

Поиск VIP/Vip в C# не выявил механизма бонуса доходов. MissionCreditReward, MissionAdvancePayment, ScienceTrophyRecycling, TradeFuelWonder, TradeRepairWonder найдены как enum, но применение соответствующих эффектов в проверенных платёжных путях не обнаружено. Наличие данных эффекта не подтверждает его использование.

## Статическое дополнение от 01.12.2026 по оружейным группам

Проверенный исходный снимок HEAD 74463ffa. Это чтение реализации, не результат запуска игры.

- `Assets/_Project/Scripts/Data/Configs/Weapon/WeaponGroupConfig.cs`, `IsValid` проверяет совпадение числа непустых ссылок `weaponConfigs` и поля `weaponCount`.
- `Assets/_Project/Scripts/Core/Services/Npc/SystemNpcRuntimeFactory.cs`, `AddRandomEnemyWeaponGroup` и `AddRandomAllyWeaponGroup` выбирают группу через `PickRandomValidWeaponGroup`. В выборе участвуют валидные группы, индекс выбирается через `UnityEngine.Random.Range`.
- `AddWeapons` проходит весь переданный список конфигов. Само поле `weaponCount` этот список не обрезает.
- `AddWeapon` проверяет повтор идентификатора через `HasWeapon`. Наличие повторных ссылок не означает установку нескольких одинаковых экземпляров.
- `Assets/_Project/Scripts/Data/Configs/Market/HullConfig.cs` хранит `MaximumHullMin/MaximumHullMax`.
- `Assets/_Project/Scripts/Data/Configs/Ship/ShipEquipmentConfig.cs` хранит `ShieldMin/ShieldMax`, `RepairPerCycleMin/RepairPerCycleMax`. Эти поля задают диапазоны генерации, наличие поля само по себе не подтверждает работу ремонта дроидом.

Численные предложения экономики хранятся отдельно в `Documentation/Economy/SF_INTEGER_WEAPON_PROFILE_V0_2.md`. Настоящее дополнение не объявляет их реализованными и не меняет production-статусы.

## Статическое дополнение от 02.12.2026: подбор и восстановление

HEAD `ff67ec4ac6337368ed9576f4f652657076d7b427`; проверена локальная рабочая копия. Это чтение исходников, без Unity/Play Mode, Android и пользовательской приёмки.

| Подтверждённая точка | Наблюдаемая логика |
|---|---|
| `Assets/_Project/Scripts/Core/Services/Npc/SystemSpaceLootService.cs`, `WithPullSpeed` | Общая скорость из `InteractionConfig.LootPullSpeedPerTick` применяется к захватам игрока и НПС. |
| Тот же файл, `TickCollection`, `TickPlayerCollection` | Движение предмета считается через `deltaTime / GameTimeState.SecondsPerDay`. Игрок тянет один выбранный предмет; остальные отмеченные ждут. Пока тянется текущий, можно отмечать следующие. При подтягивании отменяется перелёт и останавливается корабль. |
| `Assets/_Project/Content/Configs/Game/interactionConfig_01.asset` | `lootPullSpeedPerTick: 25`; это актуальное исходное значение, не предложение баланса. |
| `Assets/_Project/Content/Configs/Game/gameTimeConfig_01.asset` | `secondsPerGameTick: 1`. |
| `Assets/_Project/Scripts/Core/Services/Hangar/HangarService.Repair.cs`, `TryRepair`, `BuildRepairPlan` | Оплачиваются недостающий корпус и прочность оснащения. Восстанавливаются `CurrentHull` и `CurrentDurability`; восстановления `CurrentShield` в этом пути нет. |
| `Assets/_Project/Scripts/Core/Services/Repair/RepairService.cs`, `Repair` | Восстанавливается корпус. Этот путь также не подтверждает восстановление запаса щита. |
| Поиск `RepairPerCycle` в `Assets/_Project/Scripts/Core/Services` | Совпадений нет. Наличие параметров дроида в конфиге не подтверждает согласованное восстановление корпуса в космосе. |
| `Assets/_Project/Scripts/Core/Services/Npc/NpcLootProcessor.cs`, обработка Generated | `Kind=Item` и `Kind=Diamonds` доступны для НПС; ветка `Kind=Astralite` требует `npc.IsEnemy`. Для астралитов союзников расчёт предлагает обычные предметные строки с конкретными ItemConfig. |
| `Assets/_Project/Scripts/Data/Runtime/Galaxy/StationPaymentRules.cs`, `IsAstraliteItem` | Астралиты определяются по ID предметов. Складские запасы не становятся автоматически доступными для оплаты из активного трюма. |

Изменение общей скорости захвата затронет конкуренцию с НПС за добычу. Сохранение долей подбора 20%/50% требует проверки после применения предложений. Платное восстановление запаса щита и работа дроида остаются отмеченными разрывами между целевой моделью и найденной реализацией.

## Статическое дополнение от 02.12.2026: потери и аварийная мобильность

HEAD по-прежнему `ff67ec4a`. Найденные точки не подтверждены запуском игры.

- `Assets/_Project/Scripts/Data/Domain/Npc/SystemNpcWeaponRuntimeState.cs` хранит `InstanceId`, тип компонента, характеристики, прочность и `HasLootOrigin/LootOriginNpcType/LootOriginNpcConfigId`. Признака покупки конкретного экземпляра за рубли и признака временной непродаваемой техники в прочитанной структуре нет. Отсутствие LootOrigin не различает кредитную и рублёвую покупку.
- `Assets/_Project/Scripts/Core/Services/Combat/PlayerCombatTargetService.cs`, `RegisterPlayerDestroyed`, публикует событие уничтожения. Прочитанный обработчик в `SystemNpcCombatService.OnPlayerShipDestroyedByNpc` завершает связанные лучи и снаряды; это не восстановление игрока и не розыгрыш потерь.
- `Assets/_Project/Scripts/Core/Services/Travel/TravelService2A.cs` запрещает перелёт без бака (`FuelTankNotInstalled`); при старте с планеты/станции также проверяет двигатель (`EngineNotInstalled`). Для возвращения после гибели нужны оба компонента и доступное топливо.
- `Assets/_Project/Scripts/Core/Services/Market/PlanetMarketService.cs`, `TradeEquipment`, `CanTradeEquipment`, `EquipmentPrice`, — точки, где потребуется обеспечить непродаваемость временного экземпляра. Установка нулевой расчётной цены сама по себе не подтверждает запрет торговли и не заменяет проверку права продажи.
- `Assets/_Project/Scripts/Core/Services/Mission/MissionCargoOperations.cs`, `Grant`, выдаёт груз доставки без списания кредитов. `MissionService.AcceptMissionCore` вызывает этот метод при принятии доставки. Однако наличие подходящего предложения, место в трюме и доступность назначения проверяются отдельно.
- `Assets/_Project/Scripts/Core/Services/Mission/DeliveryMissionTargetSelector.cs`, `BuildCandidates`, включает только обнаруженные незахваченные системы с доступным путём и обитаемой планетой. Результат достижимости по топливу не является гарантией текущего предложения на доске.
- `Assets/_Project/Scripts/Data/Configs/PlanetConfig.cs`, `IsInhabited`, получает населённость из связанного `PlanetTypeConfig`. При чтении ассетов поле нужно разрешать через ссылку `planetTypeConfig`, а не искать флаг прямо в PlanetConfig.

Целевые требования ECO-087 и ECO-088 подтверждены владельцем отдельно. Розыгрыш потерь, защита рублёвых покупок, хранение права первого бесплатного восстановления и временная непродаваемая техника не объявляются реализованными на основании событий уничтожения или этой математической пробы.

## Статическое дополнение от 02.12.2026: реальные множители выстрелов

HEAD `ff67ec4a`. Прочитан `Assets/_Project/Scripts/Core/Services/Npc/SystemNpcCombatService.cs`:

| Тип | Путь | Число применений урона одному неподвижному доступному противнику за активацию |
|---|---|---|
| Beam | `TryCreateBeam`, `ApplyDueBeamDamage` | `ShotCount`; каждая порция использует `beam.TotalDamage` целиком. Метод `GetBeamDamagePortion` определён, но вызовов не найдено. |
| RapidEnergyVolley | `TryCreateTimedEnergyProjectiles` | До `ShotCount` отдельных снарядов, каждый с `weaponStats.Damage`. Времена зависят от prefab. |
| MissileSwarm | Тот же метод и `TickMissileProjectile` | До `ShotCount`; урон требует прибытия до истечения Lifetime. |
| HeavyProjectile | Ветка `TryCreateSingleProjectile` | Один снаряд с одним `weaponStats.Damage`; в runtime записывается `ShotCount=1`, независимо от значения конфигурации. |
| Wave | `TryCreateWave`, обработка NPC/Player | Одно применение к каждой подходящей цели внутри волны; возможен урон нескольким целям. Рост радиуса физической волны использует smoothstep. |

`OnGameDayChanged` вызывает `ResolveProjectiles`. У тяжёлого снаряда записывается `ImpactTick=quantTick+Lifetime−1`, что даёт отдельный путь разрешения до окончания полного покадрового Lifetime. У ракет `ImpactTick=int.MaxValue`; они разрешаются прибытием/таймаутом. Эти пути учитываются в расчёте отдельно.

`OnNpcDestroyed` завершает связанные лучи и помечает снаряды, направленные в уничтоженную цель, как промахи. Это не подтверждает немедленное удаление всех уже выпущенных снарядов уничтоженного стрелка. В расчёте полного боя требуется учитывать возможный хвост попаданий.

Прочитаны 16 связанных prefab из `Assets/_Project/Prefabs/Weapon`: в частности, очередь обычного импульсного оружия занимает 0,8 тика, а не универсальный 1 тик. Пути, хеши и извлечённые параметры сохранены в `weapon_timeline_snapshot_v0_9.json`.

Также прочитаны `ShipStatCalculator.GetEngineSpeed` и `SystemNpcRuntimeFactory`: скорость берётся из установленного двигателя. Отдельный коэффициент предельной скорости корпуса в этих путях не найден. `ShipMovementService2A.GetAcceleration` использует ускорение корпуса игрока; `SystemNpcMovementService` использует `npc.Speed` и общий множитель скорости. Это разные механические зависимости, ускорение не следует считать найденным ограничителем максимальной скорости НПС.
