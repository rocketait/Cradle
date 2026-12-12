namespace Game.Core.Simulation;

/// <summary>
/// Named kinds of ephemeral (and later persistable) world field effects.
/// Add Storm / Portal / etc. here — TickEngine steps them through one list + catalog rules.
/// </summary>
public static class WorldFieldKinds
{
    public const string Burn = "Burn";
    public const string Puddle = "Puddle";
    /// <summary>Reserved — ambient weather domain (wind shear, rain, etc.).</summary>
    public const string Storm = "Storm";
    /// <summary>Reserved — spatial anomaly / gateway footprint.</summary>
    public const string Portal = "Portal";

    public static readonly IReadOnlyList<string> All = [Burn, Puddle, Storm, Portal];

    public static bool IsValid(string? kind) =>
        !string.IsNullOrWhiteSpace(kind) &&
        All.Any(k => string.Equals(k, kind.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? kind) =>
        All.FirstOrDefault(k => string.Equals(k, kind?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Burn;
}

/// <summary>
/// Who/what authored the field — techniques today; system storms/portals later.
/// </summary>
public static class WorldFieldSources
{
    public const string Technique = "Technique";
    public const string System = "System";
    public const string Environment = "Environment";
}

/// <summary>
/// Tunable behavior for one field kind. Keep new spell/storm/portal behavior as catalog rows
/// instead of forking TickEngine step logic.
/// </summary>
public sealed record WorldFieldKindRules(
    string Kind,
    float DefaultDurationSeconds,
    float DefaultRadius,
    float PulseIntervalSeconds,
    float DamagePerPulse,
    float MoveSpeedPenalty,
    float EvaporatePerSecond,
    int MaxPerZone,
    bool ExtinguishedByWater,
    bool SpreadsSlowly,
    float SpreadChancePerPulse,
    string ColorHint);

/// <summary>
/// Central defaults for world field effects. Ephemeral in sim today; <c>CanPromoteToPersistent</c>
/// marks kinds that may later flush to SQL when age/importance warrants it.
/// </summary>
public static class WorldFieldEffectCatalog
{
    public static readonly WorldFieldKindRules Burn = new(
        Kind: WorldFieldKinds.Burn,
        DefaultDurationSeconds: 18f,
        DefaultRadius: 1.15f,
        PulseIntervalSeconds: 0.85f,
        DamagePerPulse: 4.2f,
        MoveSpeedPenalty: 0f,
        EvaporatePerSecond: 0f,
        MaxPerZone: 24,
        ExtinguishedByWater: true,
        SpreadsSlowly: true,
        SpreadChancePerPulse: 0.08f,
        ColorHint: "#f97316");

    public static readonly WorldFieldKindRules Puddle = new(
        Kind: WorldFieldKinds.Puddle,
        DefaultDurationSeconds: 45f,
        DefaultRadius: 1.35f,
        PulseIntervalSeconds: 1.0f,
        DamagePerPulse: 0f,
        MoveSpeedPenalty: 0.28f,
        EvaporatePerSecond: 0.022f,
        MaxPerZone: 32,
        ExtinguishedByWater: false,
        SpreadsSlowly: false,
        SpreadChancePerPulse: 0f,
        ColorHint: "#38bdf8");

    public static readonly WorldFieldKindRules Storm = new(
        Kind: WorldFieldKinds.Storm,
        DefaultDurationSeconds: 90f,
        DefaultRadius: 6.0f,
        PulseIntervalSeconds: 1.2f,
        DamagePerPulse: 2.0f,
        MoveSpeedPenalty: 0.12f,
        EvaporatePerSecond: 0f,
        MaxPerZone: 4,
        ExtinguishedByWater: false,
        SpreadsSlowly: false,
        SpreadChancePerPulse: 0f,
        ColorHint: "#94a3b8");

    public static readonly WorldFieldKindRules Portal = new(
        Kind: WorldFieldKinds.Portal,
        DefaultDurationSeconds: 120f,
        DefaultRadius: 1.8f,
        PulseIntervalSeconds: 2.0f,
        DamagePerPulse: 0f,
        MoveSpeedPenalty: 0f,
        EvaporatePerSecond: 0f,
        MaxPerZone: 3,
        ExtinguishedByWater: false,
        SpreadsSlowly: false,
        SpreadChancePerPulse: 0f,
        ColorHint: "#a78bfa");

    public static WorldFieldKindRules Resolve(string kind) =>
        WorldFieldKinds.Normalize(kind) switch
        {
            WorldFieldKinds.Puddle => Puddle,
            WorldFieldKinds.Storm => Storm,
            WorldFieldKinds.Portal => Portal,
            _ => Burn
        };

    /// <summary>
    /// Kinds that may later be promoted from ephemeral sim → SQL when long-lived.
    /// Burn/Puddle stay ephemeral by default; Storm/Portal are the likely promote targets.
    /// </summary>
    public static bool CanPromoteToPersistent(string kind) =>
        WorldFieldKinds.Normalize(kind) is WorldFieldKinds.Storm or WorldFieldKinds.Portal;

    public const float MergeRadius = 0.85f;
    public const float BucketExtinguishRadius = 2.4f;
    public const float WaterTechniqueExtinguishBonusRadius = 0.75f;

    /// <summary>
    /// Elemental multiplier at/below this is treated as "resisted" for field quench (e.g. Fire on stone).
    /// </summary>
    public const float ResistQuenchThreshold = 0.78f;

    /// <summary>Extra intensity drain per second on resisted surfaces (scaled by how hard the resist is).</summary>
    public const float ResistIntensityDrainPerSecond = 0.55f;

    /// <summary>Extra age acceleration on resisted surfaces (1.5 = field burns through its lifetime 1.5× faster at full resist).</summary>
    public const float ResistAgeAcceleration = 1.75f;

    /// <summary>On fuel-friendly surfaces (e.g. Fire on wood), slow aging so the field lasts longer.</summary>
    public const float FuelAgeSlowdown = 0.55f;

    public const float FuelMultiplierThreshold = 1.30f;
}
