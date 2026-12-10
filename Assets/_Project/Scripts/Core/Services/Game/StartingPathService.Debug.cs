using System;
using UnityEngine;

public sealed partial class StartingPathService
{
    internal GameRuntimeState CreateEpisodeDebugState(int episode)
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
            7 => StartingPathStep.ServiceShip,
            8 => StartingPathStep.GalaxyBriefing,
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
            player.Diamonds = Mathf.Max(0, Tutorial.StartDiamonds);
            player.PlayerShipState = _shipFactory.CreateShip(Tutorial.RangerShipReward,
                player.PlayerShipState.ActiveShipId, episode is 3 or 4 ? 0 : int.MaxValue,
                episode == 7 ? .65f : 1f, armShip: false);
            var ship = player.GetActiveShip();
            if (ShipLoadoutRules.AvailableWeapons(Tutorial.RangerShipReward,
                    ShipLoadoutRules.SelectedHull(Tutorial.RangerShipReward, ship)) < 1 ||
                ShipLoadoutRules.IsComponentMissing(ship, ShipComponentSlot.Engine) ||
                ShipLoadoutRules.IsComponentMissing(ship, ShipComponentSlot.FuelTank))
                throw new InvalidOperationException("Для учебного корабля нужны двигатель, бак и оружейный слот.");

            var weapon = Tutorial.RangerWeaponReward;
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
            5 or 6 or 7 => Tutorial.TradeDestination,
            _ => null
        };
        if (episode is >= 4 and <= 7 && (planet?.IsInhabited != true || tradeSystem == null))
            throw new InvalidOperationException("Не настроен учебный торговый маршрут.");

        var system = episode is >= 5 and <= 7 ? tradeSystem : openingSystem;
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

        if (episode == 4)
        {
            var firstDelivery = Tutorial.FirstDeliveryTemplate;
            player.Credits = (int)Math.Min(int.MaxValue,
                (long)player.Credits + Mathf.Max(0, firstDelivery?.CreditRewardMin ?? 0));
            player.Experience = Mathf.Max(0, firstDelivery?.XpRewardMin ?? 0);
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
        return state;
    }

}
