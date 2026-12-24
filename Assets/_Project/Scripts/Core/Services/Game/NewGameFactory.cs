using System.Collections.Generic;
using UnityEngine;

public class NewGameFactory
{
    private const string FallbackStarterShipConfigId = "ally_ranger_L01_01";
    private readonly IConfigService _configService;

    public NewGameFactory() : this(Bootstrapper.Instance.ServiceRegistry.Get<IConfigService>()) { }

    internal NewGameFactory(IConfigService configService)
    {
        _configService = configService;
    }

    public GameRuntimeState CreateNewGame() => CreateNewGame(IsMobileTestMode);

    internal GameRuntimeState CreateStartingPathDebugGame() => CreateNewGame(mobileTest: false);

    private GameRuntimeState CreateNewGame(bool mobileTest)
    {
        var config = _configService.NewGameConfig;
        bool startPath = !mobileTest && config.RangerShipReward != null && config.EffectiveE02WeaponReward != null &&
            config.OpeningSystem?.Station?.StationType == StationType.RangerBase;
        var startingSystem = startPath ? config.OpeningSystem : config.StartSystem;
        var save = new GameRuntimeState
        {
            Player = CreatePlayerProfile(config, startingSystem, startPath, mobileTest),
            Galaxy = GalaxyRuntimeStateFactory.CreateNewGalaxyRuntimeState(
                _configService.GalaxyConfig,
                false,
                _configService.DebugSettings != null && _configService.DebugSettings.IsUnlockAllRoutesEnabled,
                mobileTest,
                _configService.DebugSettings != null ? _configService.DebugSettings.mobileTestUnlockedSectorCount : 0,
                _configService.DebugSettings != null ? _configService.DebugSettings.mobileTestAlliedSectorCount : 0)
        };

        if (startPath)
        {
            save.Galaxy.CurrentSystemId = startingSystem.Id;
            foreach (var system in save.Galaxy.Systems)
                system.IsVisited = system.SystemId == startingSystem.Id;
        }

        return save;
    }

    private bool IsMobileTestMode =>
        _configService.DebugSettings != null && _configService.DebugSettings.mobileTestMode;

    private PlayerState CreatePlayerProfile(NewGameConfig newGameConfig, StarSystemConfig startingSystem, bool startPath, bool mobileTest)
    {
        return new PlayerState
        {
            Credits = mobileTest
                ? Mathf.Max(0, _configService.DebugSettings.mobileTestCredits)
                : startPath ? 0 : newGameConfig.StartCredit,
            Diamonds = mobileTest
                ? Mathf.Max(0, _configService.DebugSettings.mobileTestDiamonds)
                : startPath ? 0 : Mathf.Max(0, newGameConfig.StartDiamonds),
            CurrentSystemId = startingSystem.Id,
            SystemMapShipPosition = newGameConfig.StartShipPosition,
            SystemMapShipDirection = GetStartShipDirection(startingSystem, newGameConfig.StartShipPosition),
            StartingPath = startPath ? new StartingPathState
            {
                Version = StartingPathState.CurrentVersion,
                Step = StartingPathStep.WakeUp,
                StationSystemId = startingSystem.Id,
                StationId = startingSystem.Station.Id
            } : null,
            PlayerShipState = CreateStarterShip(newGameConfig, startPath, mobileTest)
        };
    }

    private ShipRuntimeState CreateStarterShip(NewGameConfig newGameConfig, bool startPath, bool mobileTest)
    {
        var starterShipConfig = ResolveStarterShipConfig(newGameConfig, mobileTest);
        int startFuel = mobileTest ? _configService.DebugSettings.mobileTestCurrentFuel : newGameConfig.StartFuel;
        return CreateShip(starterShipConfig, "runtime_ship_001", startPath && !newGameConfig.UseOpeningBalance ? int.MaxValue : startFuel,
            startPath ? newGameConfig.OpeningHullFraction : 1f, armShip: !startPath);
    }

    internal ShipRuntimeState CreateShip(AllyConfig starterShipConfig, string shipId, int startFuel,
        float hullFraction, bool armShip, WeaponConfig starterWeapon = null)
    {
        HullConfig starterHull = starterShipConfig?.HullGroup?.PickRandom();
        if (starterHull == null) throw new System.InvalidOperationException("Starter ship has no hull group.");
        var installedHull = starterHull.CreateRuntimeState("installed-hull:" + shipId);
        int hullCapacity = installedHull.MaximumDurability;
        int cargoCapacity = installedHull.CargoCapacity;
        int shieldCapacity = 0;
        int energyCapacity = 0;

        var ship = new ShipRuntimeData
        {
            ShipId = shipId,
            AllyConfigId = starterShipConfig != null
                ? starterShipConfig.Id
                : FallbackStarterShipConfigId,
            InstalledHull = installedHull,
            CurrentHull = Mathf.Clamp(Mathf.RoundToInt(hullCapacity * hullFraction), 1, hullCapacity),
            CurrentShield = shieldCapacity,
            CurrentEnergy = energyCapacity,
            CargoCapacity = cargoCapacity,
            HullCapacity = hullCapacity,
            EquippedWeaponIds = starterWeapon != null ? new List<string> { starterWeapon.Id } :
                armShip ? CreateStarterWeaponIds(starterShipConfig) : new List<string>(),
            EquippedModuleIds = new List<string>()
        };
        ShipLoadoutRules.Initialize(ship, starterShipConfig, _configService.GetWeaponConfigById, starterHull);
        var tankItem = ShipLoadoutRules.Component(ship, ShipComponentSlot.FuelTank);
        string tankId = tankItem?.ComponentConfigId;
        ship.FuelCapacity = !string.IsNullOrEmpty(tankId) && _configService.GetItemConfigById(tankId) is ShipEquipmentConfig tank
            ? tankItem.GetComponentStats(tank).FuelCapacity
            : 0;
        ship.CurrentFuel = Mathf.Clamp(startFuel, 0, ship.FuelCapacity);
        var shieldItem = ShipLoadoutRules.Component(ship, ShipComponentSlot.ShieldGenerator);
        var shieldConfig = _configService.GetItemConfigById(shieldItem?.ComponentConfigId) as ShipEquipmentConfig;
        ship.CurrentShield = shieldItem?.GetComponentStats(shieldConfig)?.ShieldCapacity ?? 0;

        return new ShipRuntimeState
        {
            ActiveShipId = ship.ShipId,
            OwnedShips = new List<ShipRuntimeData> { ship }
        };
    }

    private AllyConfig ResolveStarterShipConfig(
        NewGameConfig newGameConfig, bool mobileTest)
    {
        if (mobileTest && _configService.DebugSettings.mobileTestStarterShip != null)
            return _configService.DebugSettings.mobileTestStarterShip;

        if (newGameConfig != null &&
            newGameConfig.StarterShipConfig != null)
        {
            return newGameConfig.StarterShipConfig;
        }

        return _configService.GetAllyConfigById(FallbackStarterShipConfigId);
    }

    private static Vector3 GetStartShipDirection(StarSystemConfig system, Vector3 startingPosition)
    {
        if (system?.Sun == null)
        {
            return Vector3.up;
        }

        Vector2 shipPosition = startingPosition;
        Vector2 sunPosition = system.Sun.LocalOffset;

        Vector2 directionToSun =
            sunPosition -
            shipPosition;

        if (float.IsNaN(directionToSun.x) ||
            float.IsNaN(directionToSun.y) ||
            float.IsInfinity(directionToSun.x) ||
            float.IsInfinity(directionToSun.y) ||
            directionToSun.sqrMagnitude <= 0.0001f)
        {
            return Vector3.up;
        }

        Vector2 normalizedDirection =
            directionToSun.normalized;

        return new Vector3(
            normalizedDirection.x,
            normalizedDirection.y,
            0f);
    }

    private List<string> CreateStarterWeaponIds(
        AllyConfig starterShipConfig)
    {
        var weaponIds =
            new List<string>();

        if (starterShipConfig != null && starterShipConfig.WeaponConfigs != null)
        {
            IReadOnlyList<WeaponConfig> weapons =
                starterShipConfig.WeaponConfigs;

            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponConfig weapon =
                    weapons[i];

                if (weapon == null)
                    continue;

                if (string.IsNullOrWhiteSpace(weapon.Id))
                    continue;

                weaponIds.Add(weapon.Id);
            }
        }

        if (weaponIds.Count == 0)
            weaponIds.Add(_configService.NewGameConfig?.RangerWeaponReward?.Id ?? "weapon_common_pulse_bronze_L01_01");

        return weaponIds;
    }
}
