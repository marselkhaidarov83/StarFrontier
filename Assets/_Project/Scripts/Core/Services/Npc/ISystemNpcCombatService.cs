public interface ISystemNpcCombatService
{
    int ActiveProjectileCount { get; }

    void Tick(StarSystemConfig starSystem, int quantTick);

    void TickProjectiles(float deltaTime);
    void EndTrainingShots(string droneId);

    void ForceAttackOnce(string shooterNpcId, int quantTick);

    bool TryCreatePlayerProjectile(string targetNpcId, string weaponConfigId, int quantTick);

    bool TryCreatePlayerProjectile(
        string targetNpcId,
        string weaponConfigId,
        int quantTick,
        SystemNpcWeaponRuntimeState installedWeapon);

    bool TryCreatePlayerLootProjectile(string lootId, string weaponConfigId, int quantTick);

    bool TryCreatePlayerLootProjectile(
        string lootId,
        string weaponConfigId,
        int quantTick,
        SystemNpcWeaponRuntimeState installedWeapon);

    bool TryGetProjectile(
        string projectileId,
        out GalaxyNpcProjectileRuntimeState projectile);

    bool TryGetBeam(
        string beamId,
        out CombatBeamRuntimeState2A beam);

    bool TryGetWave(
        string waveId,
        out CombatWaveRuntimeState2A wave);
}
