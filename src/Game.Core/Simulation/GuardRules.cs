using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>Citizen-home vandalism scoring and guard aggro thresholds.</summary>
public static class GuardRules
{
    /// <summary>Vandalism points added when a structure tile inside a home zone is damaged.</summary>
    public const float DamagePoints = 12f;

    /// <summary>Extra points when a home-zone structure is destroyed.</summary>
    public const float DestroyBonusPoints = 40f;

    /// <summary>Score at which nearby guards aggro the vandal.</summary>
    public const float AggroThreshold = 55f;

    /// <summary>Passive decay of vandalism score per second.</summary>
    public const float DecayPerSecond = 1.5f;

    public const float GuardChaseSpeed = 2.4f;
    public const float GuardAttackRange = 1.35f;
    public const float GuardAttackCooldown = 1.1f;
    public const float GuardAttackDamage = 12f;

    public static bool IsInsideHome(GuardHomeZone home, string zoneId, float x, float y, float z) =>
        string.Equals(home.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) &&
        x >= home.MinX && x <= home.MaxX &&
        y >= home.MinY && y <= home.MaxY &&
        z >= home.MinZ && z <= home.MaxZ;

    public static float ApplyStructureDamage(
        float currentScore,
        bool destroyed) =>
        currentScore + DamagePoints + (destroyed ? DestroyBonusPoints : 0f);

    public static float DecayScore(float currentScore, float dt) =>
        MathF.Max(0f, currentScore - DecayPerSecond * MathF.Max(0f, dt));

    public static bool ShouldAggro(float vandalismScore, float? threshold = null) =>
        vandalismScore >= (threshold ?? AggroThreshold);
}
