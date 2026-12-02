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

## Статическое дополнение от 02.12.2026: выбор цели и событийные ограничения

Повторно прочитанный HEAD `a628be05c356863b6242c62a0afe2b065f5b4ebc`. Проверка `Calculations/combat_source_guard_v0_12.js` в документации экономики сверила 387 исходных файлов с расчётным снимком: изменений хешей не найдено. Дополнительные текущие исходники и их SHA-256 сохранены отдельно в результате этой проверки. Это не Unity/Play Mode.

- `Assets/_Project/Scripts/Core/Services/Npc/SystemNpcCombatService.cs`, `FindTarget`: враг сначала выбирает ближайшего доступного союзного НПС. Игрок рассматривается только при отсутствии такой цели. `FindNearestNpcTarget` проверяет доступность для боя, но не дальность конкретного орудия. Позже `TryCreateProjectile` отклоняет атаку за пределами `weaponStats.Range`, не переключаясь в этом месте на близкого игрока. Поведение движения отдельно выбирает случайный RuntimeNpcId через `SystemNpcBehaviorService.FindCombatTargetId`; нельзя автоматически считать цель движения и ближайшую цель стрельбы одной и той же.
- Тот же сервис, `TryCreateProjectile`: характеристики оружия НПС разыгрываются через `WeaponConfig.RollRuntimeStats` с включённым текущим тиком. В `TryCreatePlayerProjectile` берутся `installedWeapon.RolledStats`, а повторный бросок служит fallback при отсутствии установленного экземпляра. Постоянный бросок НПС — отдельное упрощение ранней модели, а не утверждение о коде.
- `Assets/_Project/Scripts/Data/Configs/Weapon/WeaponConfig.cs`, `RollRuntimeStats(System.Random)`: целые равномерные диапазоны включают обе границы; порядок бросков включает также размер, энергоцену и боезапас. Модель LCG не заявляет побитного соответствия исходной последовательности System.Random.
- `Assets/_Project/Scripts/Core/Services/Combat/PlayerAttackService.cs`, `OnNpcDeathConfirmed`: при уничтожении назначенной оружию враждебной цели в текущей системе выбирает режим паузы и вызывает `SetPaused(true)`. `SystemNpcRuntimeService.ApplyDamage` публикует `SystemNpcDeathConfirmedEvent2A` при переходе в гибель до обычных уведомлений/очистки. Событие отличается от обычного despawn. Расчёт боевых секунд предполагает немедленное продолжение; действия игрока в паузе требуют отдельного времени.
- `Assets/_Project/Scripts/Data/Runtime/Galaxy/StationInfrastructureRules.cs`, `AutoRepair`: саморемонт станции не работает при `hasEnemies`, захвате, разрушении/неоперационном состоянии и активном восстановлении. Он начисляет `HealthPerTick` за завершённые тики, а не кадры.
- `Assets/_Project/Scripts/Core/Services/Station/StationInfrastructureService.cs`, `GetRangerAttackProbability`: источник вероятности — действующая база рейнджеров сектора. `SystemNpcBehaviorService` применяет шанс при выборе следующего допустимого поведения рейнджера; это не вероятность выстрела каждый тик. При неудаче EngageEnemies исключается из последующего взвешенного выбора.

Вопрос о целевом приоритете игрока/союзного НПС задан владельцу для дальнейшего расчёта. Ответа на момент записи нет; правило не объявлено изменённым и не записано как принятое решение. Предложения чисел находятся в `Documentation/Economy/SF_TRIO_EVENT_BALANCE_V0_12.md` и `SF_ENGINE_SPEED_V0_10.md`.

### Уточнение после указания владельца использовать behavior

Повторно прочитанный HEAD `9a5f9ecbcead9bdc87bc12f6aa4406aa31182e30`. Прежний вопрос о новом общем приоритете целей снят; владелец направил к существующей модели поведения, а не подтвердил предложенный новый алгоритм.

- `Assets/_Project/Scripts/Data/Configs/Enemy/EnemyConfig.cs` связывает сценарии с `NpcBehaviourScenarioConfig`. Прочитаны все 90 `.asset` в `Assets/_Project/Content/Configs/Population/NpcBehaviourScenarios/Enemy` — три фракции, десять уровней, три сценария.
- В Normal все 30 профилей задают PatrolSystem=40, PlanetToPlanetTravel=35, StayOnPlanetForDays=25. Это веса выбора при доступности действий, а не частоты выполнения в секунду.
- В EnemySystemInvasion все 30 профилей задают только EngageEnemies с весом 100. Именно этот сценарий ResolveBehaviorScenario выбирает для врага в захваченной системе с угрозой.
- В EnemyInvasion веса различаются по фракциям и ступеням уровней. Например, у ИИ L01: EngageEnemies=40, AttackScienceStation=35, AttackRangerBaseStation=22, AttackTradeStation=16, AttackMedicalStation=12, AttackMilitaryStation=8; также есть атаки на роли НПС с весами 24/18/14/10/8. Древние и Заражённые имеют иной порядок предпочтений целей. Не заменять весь сценарий общей атакой игрока и не трактовать перечисленные веса как готовые проценты без фильтра доступности и матрицы переходов.
- `SystemNpcBehaviorService.PickScenarioBehavior` фильтрует доступность и переходы; `SetupEngageEnemies`/`TickEngageEnemies` задают цель движения через `FindCombatTargetId`. Сервис стрельбы затем отдельно выбирает свою цель. Модель должна учитывать эту разницу.
- `AttackMilitaryAlly`…`AttackMedicAlly` (200–204) присутствуют в enum и конфигурациях вторжения. В прочитанных переключателях Setup/Tick/CanUse и в найденных runtime-ссылках обработка этих конкретных действий не подтверждена: Setup попадает в default со сбросом HasActiveBehavior. Не объявлять эти настроенные атаки работающими по одному наличию весов. Это разрыв реализации, а не необходимость заново согласовать с владельцем наличие самой модели поведения.

Данный проход — статический аудит; код игры не изменялся, запуск поведения в Unity не проводился.

### Сведение союзных входов кампании, 02.12.2026

На HEAD `4f7ed571b8224e41c02c0372d062752c7f4e7f3f` добавлено воспроизводимое статическое извлечение `Documentation/Economy/Calculations/campaign_inputs_v0_13.js`. Оно разрешает GUID конфигов пятидесяти союзников, их 250 оружейных групп и 120 сценарных привязок, популяции 51 системы, 16 правил союзного пополнения и пяти станционных таблиц. Результат и границы расчёта описаны в `Documentation/Economy/SF_CAMPAIGN_INPUTS_V0_13.md`.

Подтверждённые места: `Assets/_Project/Scripts/Data/Enums/Npc/AllyRole2A.cs` задаёт Ranger=0, Military=10, Trader=20, Science=30, Medic=40. `SystemNpcBehaviorService.ResolveBehaviorScenario` при угрозе возвращает союзнику `EnemyInvasion`; наличие третьей сценарной привязки в ассете не подтверждает её выбор этим методом. `SystemNpcCombatService.CanFight` требует доступности корабля вне планеты, боевого поведения/состояния движения, оружия и отсутствия отступления. Границы численности из AllySpawnRuleConfig не равны числу одновременно стреляющих кораблей. Общие `equipment_group_ally_Lxx_01` связывают щитовые компоненты с несколькими ролями; предлагаемые изменения общих щитов должны применяться к соответствующим НПС в математической модели. Это дополнение карты реализации; production-статусы не менялись.
