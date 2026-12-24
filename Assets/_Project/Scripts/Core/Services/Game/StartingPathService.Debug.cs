using System;
using System.Linq;
using UnityEngine;

public sealed partial class StartingPathService
{
    internal GameRuntimeState CreateSkippedTutorialDebugState()
    {
        var state = CreateEpisodeDebugState(8, atBase: true);
        var path = state.Player.StartingPath;
        var sectorConfig = _config.GetAllSectors().FirstOrDefault(sector => sector != null && sector.Order == 2);
        if (sectorConfig?.Systems is not { Length: > 0 })
            throw new InvalidOperationException("Не настроена карта второго сектора.");

        var sector = state.Galaxy.Sectors.Find(item => item?.SectorId == sectorConfig.Id) ??
            throw new InvalidOperationException("В тестовой галактике нет второго сектора.");
        sector.IsUnlocked = true;
        foreach (var systemConfig in sectorConfig.Systems)
        {
            var system = systemConfig == null ? null :
                state.Galaxy.Systems.Find(item => item?.SystemId == systemConfig.Id);
            if (system == null)
                throw new InvalidOperationException("Не найдена система второго сектора.");
            system.IsDiscovered = true;
        }

        path.Step = StartingPathStep.Completed;
        path.SectorMapGranted = true;
        path.PendingStory.Clear();
        path.StoryPage = 0;
        return state;
    }

    internal GameRuntimeState CreateEpisodeDebugState(int episode, bool atBase = false)
    {
        var state = _shipFactory.CreateStartingPathDebugGame();
        var player = state.Player;
        var path = player.StartingPath ??
            throw new InvalidOperationException("Не настроен стартовый путь.");
        state.MissionBlock = new RuntimeMissionSaveBlock();
        if (episode == 1) return state;

        var openingSystem = Tutorial.OpeningSystem;
        var tradeSystem = Tutorial.TradeRoute?.GetOtherSystem(openingSystem.Id);
        path.Step = episode switch
        {
            2 => StartingPathStep.AdaptLanguage,
            3 => StartingPathStep.FirstDelivery,
            4 => StartingPathStep.BuyTradeCargo,
            5 => StartingPathStep.AcceptRecon,
            6 => StartingPathStep.AcceptTraining,
            7 => StartingPathStep.BuyUpgrade,
            8 => atBase ? StartingPathStep.GalaxyBriefing : StartingPathStep.ReturnToBase,
            _ => throw new ArgumentOutOfRangeException(nameof(episode))
        };
        path.OpeningJournalOpened = true;
        path.SeenStory.Add(StartingPathStoryCue.Awakening);

        if (episode >= 3)
        {
            string registeredName = Player?.PlayerName;
            player.PlayerName = string.IsNullOrWhiteSpace(registeredName) || registeredName == player.PlayerName
                ? "Алекс" : registeredName;
            player.Credits = Mathf.Max(0, Tutorial.RangerCreditReward);
            player.Diamonds = Mathf.Max(0, Tutorial.EffectiveRangerDiamondReward);
            player.PlayerShipState = _shipFactory.CreateShip(Tutorial.RangerShipReward,
                player.PlayerShipState.ActiveShipId, episode is 3 or 4 ? 0 : int.MaxValue,
                episode == 7 ? .65f : 1f, armShip: false);
            var ship = player.GetActiveShip();
            if (ShipLoadoutRules.AvailableWeapons(Tutorial.RangerShipReward,
                    ShipLoadoutRules.SelectedHull(Tutorial.RangerShipReward, ship)) < 1 ||
                ShipLoadoutRules.IsComponentMissing(ship, ShipComponentSlot.Engine) ||
                ShipLoadoutRules.IsComponentMissing(ship, ShipComponentSlot.FuelTank))
                throw new InvalidOperationException("Для учебного корабля нужны двигатель, бак и оружейный слот.");

            var weapon = Tutorial.EffectiveE02WeaponReward;
            path.WeaponInstanceId = "starting-path:weapon:" + ship.ShipId;
            ship.InstalledWeapons.Add(new SystemNpcWeaponRuntimeState
            {
                InstanceId = path.WeaponInstanceId,
                WeaponConfigId = weapon.Id,
                SlotIndex = 0,
                CurrentDurability = weapon.MaximumDurability,
                MaximumDurability = weapon.MaximumDurability,
                RolledStats = weapon.RollRuntimeStats(0)
            });
            ship.EquippedWeaponIds[0] = weapon.Id;
        }

        PlanetConfig planet = episode switch
        {
            4 => Tutorial.TradeOrigin,
            8 when atBase => null,
            5 or 6 or 7 or 8 => Tutorial.TradeDestination,
            _ => null
        };
        if (episode >= 4 && path.Step != StartingPathStep.GalaxyBriefing &&
            (planet?.IsInhabited != true || tradeSystem == null))
            throw new InvalidOperationException("Не настроен учебный торговый маршрут.");

        var system = episode >= 5 && planet != null ? tradeSystem : openingSystem;
        player.CurrentSystemId = state.Galaxy.CurrentSystemId = system.Id;
        state.Galaxy.Systems.Find(item => item.SystemId == system.Id).IsVisited = true;
        if (planet == null)
        {
            player.CurrentStationId = openingSystem.Station.Id;
            player.SystemMapShipPosition = openingSystem.Station.LocalOffset;
        }
        else
        {
            player.CurrentPlanetId = planet.Id;
            player.SystemMapShipPosition = Registry.Get<IOrbitalMotionService>().GetPlanetCurrentPosition(planet.PlanetOrbit);
        }

        if (episode >= 4)
        {
            var firstDelivery = Tutorial.FirstDeliveryTemplate;
            var completedRecon = episode >= 6 ? Tutorial.TrainingReconTemplate : null;
            player.Credits = (int)Math.Min(int.MaxValue,
                (long)player.Credits + Mathf.Max(0, firstDelivery?.CreditRewardMin ?? 0) +
                Mathf.Max(0, completedRecon?.RewardCredits ?? 0));
            player.Experience = (int)Math.Min(int.MaxValue,
                (long)Mathf.Max(0, firstDelivery?.XpRewardMin ?? 0) + Mathf.Max(0, completedRecon?.XpRewardMin ?? 0));
        }
        if (episode == 4)
        {
            path.DepartedStartingStation = true;
            path.SeenStory.Add(StartingPathStoryCue.FirstPayment);
            path.PendingStory.Add(StartingPathStoryCue.MarketAdvice);
        }
        if (episode == 5)
        {
            var commodity = Tutorial.TradeCommodity ??
                throw new InvalidOperationException("Не настроен учебный товар.");
            path.TradeQuantity = 1;
            path.TradeCommodityId = commodity.Id;
            path.TradeCost = Mathf.Max(1, commodity.BasePrice);
            path.TradeRevenue = path.TradeCost + 1;
        }
        if (episode == 7)
        {
            var cargo = Tutorial.FirstDeliveryCargo ??
                throw new InvalidOperationException("Не настроен предмет учебного трофея.");
            if (!player.GetActiveShip().Cargo.AddItem(cargo.Id, 1, player.GetActiveShip().CargoCapacity))
                throw new InvalidOperationException("В трюме нет места для учебного трофея.");
            path.SeenStory.Add(StartingPathStoryCue.TrophyRecovered);
            path.PendingStory.Add(StartingPathStoryCue.ServiceAdvice);
            path.PendingStory.Add(StartingPathStoryCue.UpgradeAdvice);
            path.TrainingNpcId = DronePrefix + "debug";
            path.CollectedTrophies = AllTrophies;
            var trophy = Tutorial.TrainingTrophyWeapon;
            if (trophy != null)
                player.GetActiveShip().CargoEquipment.Add(new SystemNpcWeaponRuntimeState
                {
                    InstanceId = TrophyPrefix + path.TrainingNpcId + "_1",
                    WeaponConfigId = trophy.Id,
                    CurrentDurability = trophy.MaximumDurability,
                    MaximumDurability = trophy.MaximumDurability,
                    RolledStats = trophy.RollRuntimeStats(1)
                });
            player.Credits += Mathf.Max(1, Tutorial.TrainingCreditTrophy);
            player.Diamonds++;
        }
        if (episode == 8)
        {
            path.DepartedStartingStation = true;
            path.StoryInitialized = true;
            if (atBase)
            {
                path.SeenStory.Add(StartingPathStoryCue.UpgradeInstalled);
                path.PendingStory.Add(StartingPathStoryCue.ReturnBriefing);
                path.StoryPage = 0;
            }
            else
            {
                path.PendingStory.Add(StartingPathStoryCue.UpgradeInstalled);
                path.StoryPage = 1; // E08 starts with the base call after the pilot's E07 line.
            }
        }
        return state;
    }

}
