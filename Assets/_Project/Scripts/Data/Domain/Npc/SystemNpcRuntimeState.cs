using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class SystemNpcRuntimeState
{
    [Header("Identity")]
    public string RuntimeNpcId;
    public SystemNpcType NpcType;
    public string DisplayName;

    public string ConfigId;
    public string SpawnRuleId;
    public string GroupRuntimeId;

    [Header("Identity Details")]
    public AllyRole2A AllyRole;
    public int Level = 1;

    [Header("System Location")]
    public string OriginSystemId;
    public string CurrentSystemId;
    public string TargetSystemId;
    public Vector3 TargetSystemExitPoint;
    public Vector3 TargetSystemEntryPoint;

    [Header("Planet Location")]
    public string CurrentPlanetId;
    public string TargetPlanetId;
    public bool IsOnPlanet;

    [Header("Position")]
    public Vector3 CurrentPosition;
    public Vector3 StartPosition;
    public Vector3 TargetPosition;
    public Vector3 CurrentMovementTargetPosition;

    public Vector3 TickMovementTargetPosition;
    public Vector3 TickMovementDirection = Vector3.up;
    public Vector3 FacingDirection = Vector3.up;
    public float TurnRadius = 60f;
    public int TickMovementDirectionTick = -1;
    public bool TickMovementArrived;

    // Runtime-only movement credit in game ticks, independent of scheduling/frame rate.
    [NonSerialized] public double MovementAccountedThroughTicks = -1d;
    [NonSerialized] public double PendingMovementTicks;

    [Header("Travel")]
    public SystemNpcTravelState TravelState;
    public float TravelProgress01;
    public int TravelStartTick;
    public int TravelEndTick;
    public bool IsWaitingForInitialRouteBuild;
    public bool ReleaseFromPlanetAfterInitialRouteBuild;
    public string InitialRouteBuildPlanetId;

    [Header("Behavior")]
    public SystemNpcBehaviorType PrevBehavior;
    public SystemNpcBehaviorType CurrentBehavior;
    public int BehaviorStartedTick;
    public int BehaviorEndsTick;
    public bool HasActiveBehavior;
    public bool CanChangeLocationOnRestore;
    public AllyBehaviourScenario CurrentBehaviorScenario;

    [Header("Behavior Context")]
    public int DaysToStayOnPlanet;
    public int DaysStayedOnPlanet;
    public string BehaviorTargetRuntimeNpcId;

    [Header("Combat")]
    public SystemNpcCombatState CombatState;
    public string CurrentTargetRuntimeNpcId;
    public bool IsFighting;
    public bool IsAggressiveToPlayer;
    public bool WasDamagedByPlayer;

    [Header("Stats")]
    public int MaxHull;
    public int CurrentHull;

    public int MaxShield;
    public int CurrentShield;

    public int MaxEnergy;
    public int CurrentEnergy;

    public int Speed;

    [Header("Life")]
    public SystemNpcLifeState LifeState;
    public bool IsAlive;
    public int DestroyedAtTick;
    public int NextRespawnTick;

    [Header("Rewards / Contribution")]
    public bool WasKilledByPlayer;
    public int CreditReward;
    public int XpReward;
    public int DangerTier;

    [Header("Weapons")]
    public List<SystemNpcWeaponRuntimeState> Weapons = new();

    // Installed equipment is distinct from weapons and loose cargo. Loot rules are configured separately.
    public HullEquipmentRuntimeState InstalledHull;
    public List<SystemNpcWeaponRuntimeState> InstalledComponents = new();

    [Header("Loot inventory (regenerated from config on load)")]
    public int CargoCapacity;
    public List<NpcCargoBatchRuntimeState> CargoBatches = new();
    public List<SystemNpcWeaponRuntimeState> CargoEquipment = new();
    public List<int> ProcessedLootRuleIndexes = new();
    public bool DeathLootProcessed;

    [Header("Ranger loot collection")]
    public string LootTargetId;
    public int LastLootPullTick = -1;

    public int FreeCargoCapacity
    {
        get
        {
            int used = 0;
            if (CargoBatches != null)
                foreach (NpcCargoBatchRuntimeState batch in CargoBatches)
                    if (batch != null)
                        used += Math.Max(0, batch.Quantity);
            return Math.Max(0, CargoCapacity - used);
        }
    }

    public void ResetLootForNewFlight()
    {
        ProcessedLootRuleIndexes ??= new List<int>();
        ProcessedLootRuleIndexes.Clear();
        DeathLootProcessed = false;

        if (CargoBatches == null)
            return;

        int number = 1;
        foreach (NpcCargoBatchRuntimeState batch in CargoBatches)
            if (batch != null && batch.Quantity > 0)
                batch.BatchNumber = number++;
    }

    public bool IsEnemy => NpcType == SystemNpcType.Enemy;
    public bool IsAlly => NpcType == SystemNpcType.Ally;
    public bool IsPirate => NpcType == SystemNpcType.Pirate;
    public bool IsTraining => NpcType == SystemNpcType.Training;
    public bool TrainingCombatant;
    public bool IsHostileToPlayer => IsEnemy || IsPirate || (IsTraining && TrainingCombatant && IsAggressiveToPlayer);

    public bool IsInSystem(string systemId)
    {
        return IsAlive && CurrentSystemId == systemId;
    }

    public bool IsAvailableForCombat()
    {
        return IsAlive && !IsOnPlanet && LifeState == SystemNpcLifeState.Alive;
    }

    public void ApplyDamageResult(
        int currentShield,
        int currentHull)
    {
        if (!IsAlive)
            return;

        CurrentShield = Mathf.Max(0, currentShield);
        CurrentHull = Mathf.Max(0, currentHull);

        if (CurrentHull <= 0)
        {
            CurrentHull = 0;
            IsAlive = false;
            LifeState = SystemNpcLifeState.Destroyed;
        }
    }

    public void Annihilate()
    {
        IsAlive = false;
        LifeState = SystemNpcLifeState.Annihilated;
        IsOnPlanet = true;
        TravelState = SystemNpcTravelState.OnPlanet;
        CombatState = SystemNpcCombatState.None;
        IsFighting = false;
        HasActiveBehavior = false;
    }

    public float getShotDistance()
    {
        float distance = 0f;

        foreach (SystemNpcWeaponRuntimeState item in Weapons)
            distance = Math.Max(distance, item.ShotDistance);

        return distance;
    }
}
