namespace Game.Core.Models;

/// <summary>
/// Represents a persistent player character in the world, including Sacred Arts core progression
/// and per-character cultivation stats/multipliers (ready for Iron Bodies, Cycling Techniques, and Elixirs).
/// Uses <see cref="Version"/> as an optimistic concurrency token when flushing state to SQL.
/// </summary>
public sealed class PlayerCharacter
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AccountId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Stage { get; set; } = "Foundation";

    public string ZoneId { get; set; } = "StartingValley_Center";

    public float X { get; set; } = 0f;

    public float Y { get; set; } = 0f;

    /// <summary>
    /// Continuous vertical elevation Z in world height units (0.0 = ground level, +1.0 = upper story, -1.0 = subterranean).
    /// </summary>
    public float Z { get; set; } = 0f;

    /// <summary>
    /// Current physical vitality / health points of this character.
    /// </summary>
    public float Health { get; set; } = 100f;

    /// <summary>
    /// Maximum physical health points (scales upward on cultivation Stage breakthroughs).
    /// </summary>
    public float MaxHealth { get; set; } = 100f;

    /// <summary>
    /// Current hunger (0–<see cref="MaxHunger"/>). Food restores; drains slowly out of combat.
    /// </summary>
    public float Hunger { get; set; } = 100f;

    /// <summary>Maximum hunger capacity.</summary>
    public float MaxHunger { get; set; } = 100f;

    /// <summary>
    /// Current thirst (0–<see cref="MaxThirst"/>). Drink restores; drains a little faster than hunger.
    /// </summary>
    public float Thirst { get; set; } = 100f;

    /// <summary>Maximum thirst capacity.</summary>
    public float MaxThirst { get; set; } = 100f;

    /// <summary>
    /// Dominant madra aspect stored in this character's core (Foundation starts as "Pure").
    /// </summary>
    public string CoreAspect { get; set; } = "Pure";

    /// <summary>
    /// Target aspect currently tinting this core while cycling a compatible non-matching Vital Aura.
    /// </summary>
    public string? AttunementAspect { get; set; }

    /// <summary>
    /// Gradual affinity-shift progress (0–100%) toward <see cref="AttunementAspect"/>.
    /// </summary>
    public float AttunementProgress { get; set; } = 0f;

    /// <summary>
    /// Current Madra fullness in the core. Supports overcharging up to <see cref="OverchargeLimitRatio"/>
    /// and deficit casting down to -<see cref="UnderchargeLimitRatio"/>.
    /// </summary>
    public float MadraCurrent { get; set; } = 50f;

    /// <summary>
    /// Base Madra capacity of the core (expands permanently during fresh overcharge/undercharge swings).
    /// </summary>
    public float MadraMax { get; set; } = 100f;

    /// <summary>
    /// Continuous core advancement density across stages (0–100 Foundation, 100–200 Copper,
    /// 200–300 Iron, 300–400 Jade). Built by focusing positive stored Madra; never resets on breakthrough.
    /// </summary>
    public float CoreDensity { get; set; } = 0f;

    /// <summary>
    /// Current Madra channel strain (0–100%). Reaching 100% triggers a temporary Channel Burn lockout.
    /// </summary>
    public float ChannelHeat { get; set; } = 0f;

    /// <summary>
    /// Unique per-character seed persisted at creation for personal harmonic resonance discovery.
    /// </summary>
    public int ResonanceSeed { get; set; }

    /// <summary>
    /// Sacred Valley clan affiliation id (<c>wei</c> / <c>li</c> / <c>kazan</c> / <c>clanless</c>).
    /// Sets Path Goal + signature technique visibility; core still starts Pure.
    /// </summary>
    public string ClanId { get; set; } = "clanless";

    /// <summary>
    /// Optional mountain school affiliation id (<c>heavens-glory</c> / <c>golden-sword</c> / <c>fallen-leaf</c> / <c>holy-wind</c>).
    /// When set, school is the single primary faction and <see cref="ClanId"/> is forced clanless.
    /// </summary>
    public string? SchoolId { get; set; }

    /// <summary>
    /// JSON object of Sacred Valley faction id → reputation
    /// (e.g. <c>{"wei":12,"heavens-glory":5}</c>). Enables return/switch after leaving a primary.
    /// </summary>
    public string FactionReputationJson { get; set; } = "{}";

    /// <summary>
    /// JSON array of teach-unlock keys (technique/cycling ids or primers) from quests/books
    /// that gate <c>LearnFromNpc</c> lessons.
    /// </summary>
    public string UnlockedTeachIdsJson { get; set; } = "[]";

    // --- Per-Character Cultivation Stats & Multipliers ---

    /// <summary>
    /// Fraction of <see cref="MadraMax"/> (default 0.50 = 50%) the core must swing across
    /// to reset overcharge/undercharge core-growth diminishing returns.
    /// </summary>
    public float CoreSwingThreshold { get; set; } = 0.50f;

    /// <summary>
    /// Maximum overcharge ratio above base capacity (default 1.25 = 125% of MadraMax).
    /// </summary>
    public float OverchargeLimitRatio { get; set; } = 1.25f;

    /// <summary>
    /// Maximum negative deficit ratio below zero (default 0.25 = -25% of MadraMax).
    /// </summary>
    public float UnderchargeLimitRatio { get; set; } = 0.25f;

    /// <summary>
    /// Base passive core-affinity Madra regeneration per second.
    /// </summary>
    public float MadraRegenRate { get; set; } = 0.18f;

    /// <summary>
    /// Multiplier on Madra drawn while actively Cycling.
    /// </summary>
    public float CycleEfficiencyMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Multiplier on CoreDensity gained while actively Focusing.
    /// </summary>
    public float FocusEfficiencyMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Multiplier on Channel Strain applied by cycling, focusing, and casting (lower = stronger channels).
    /// </summary>
    public float ChannelStrainMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Base Channel Strain recovery per second when channels are resting.
    /// </summary>
    public float ChannelRecoveryRate { get; set; } = 3.5f;

    /// <summary>
    /// Multiplier on permanent <see cref="MadraMax"/> expansion during overcharge/undercharge swings.
    /// </summary>
    public float CoreGrowthMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Diminishing-return fatigue (0..1) on overcharge MadraMax growth; resets when Madra drops below CoreSwingThreshold.
    /// </summary>
    public float OverchargeFatigue { get; set; } = 0f;

    /// <summary>
    /// Diminishing-return fatigue (0..1) on negative-Madra MadraMax growth; resets when Madra rises above CoreSwingThreshold.
    /// </summary>
    public float UnderchargeFatigue { get; set; } = 0f;

    // --- Multi-Core Splitting & Rapid-Switch Stats ---

    /// <summary>
    /// Currently selected active <see cref="PlayerCore.Id"/> for cycling, focusing, and casting.
    /// </summary>
    public Guid? ActiveCoreId { get; set; }

    /// <summary>
    /// Fraction of <see cref="PlayerCore.MadraMax"/> retained by EACH half when splitting a core
    /// (default 0.40 = 40% / 40% split with 20% lost; improvable with core-splitting mastery).
    /// </summary>
    public float CoreSplitRetentionRatio { get; set; } = 0.40f;

    /// <summary>
    /// Base Channel Strain inflicted when rapidly switching between split cores in quick succession.
    /// </summary>
    public float CoreSwitchStrainCost { get; set; } = 14.0f;

    /// <summary>
    /// All Madra cores owned by this character (1 by default; up to 3 via Core Splitting).
    /// </summary>
    public List<PlayerCore> Cores { get; set; } = new();

    /// <summary>
    /// Custom or learned Sacred Arts techniques bound to this character's spirit (persisted in SQL).
    /// </summary>
    public List<PlayerTechnique> Techniques { get; set; } = new();

    /// <summary>
    /// Mundane / Sacred-Arts-mirror trade skills (Wurm-style tree). Catalog lives in code; progress persists in SQL.
    /// </summary>
    public List<PlayerSkill> Skills { get; set; } = new();

    /// <summary>
    /// JSON array of mundane craft recipe ids discovered via station storage or NPC teachers
    /// (e.g. <c>["combine-fine-haft"]</c>).
    /// </summary>
    public string DiscoveredRecipesJson { get; set; } = "[]";

    /// <summary>
    /// JSON array of Sacred Arts technique blueprint ids taught by NPCs (Path signatures, etc.).
    /// </summary>
    public string DiscoveredTechniqueIdsJson { get; set; } = "[]";

    /// <summary>
    /// JSON array of rune catalog ids learned via the flat Runes page / teaches (starter keep-away is always known).
    /// </summary>
    public string DiscoveredRuneIdsJson { get; set; } = "[]";

    /// <summary>
    /// JSON array of cycling technique ids taught by NPCs. <c>Balanced</c> is always available.
    /// </summary>
    public string DiscoveredCyclingIdsJson { get; set; } = "[]";

    /// <summary>
    /// JSON array of quest progress rows (<see cref="PlayerQuestProgress"/>). Invisible quests stay Hidden until discovered.
    /// </summary>
    public string QuestProgressJson { get; set; } = "[]";

    /// <summary>
    /// Ensures this character has at least one <see cref="PlayerCore"/> and returns the currently active core.
    /// </summary>
    public PlayerCore EnsureActiveCore()
    {
        if (Cores.Count == 0)
        {
            var primary = new PlayerCore
            {
                Id = ActiveCoreId ?? Guid.NewGuid(),
                CharacterId = Id,
                CoreIndex = 0,
                Name = "Primary Core",
                AspectCompositionJson = CoreAspectMix.SingleAspectJson(CoreAspect),
                ActiveCyclingTechnique = CyclingTechniques.Balanced,
                MadraCurrent = MadraCurrent,
                MadraMax = MadraMax,
                CoreDensity = CoreDensity,
                CoreSwingThreshold = CoreSwingThreshold,
                OverchargeLimitRatio = OverchargeLimitRatio,
                UnderchargeLimitRatio = UnderchargeLimitRatio,
                MadraRegenRate = MadraRegenRate,
                CycleEfficiencyMultiplier = CycleEfficiencyMultiplier,
                FocusEfficiencyMultiplier = FocusEfficiencyMultiplier,
                CoreGrowthMultiplier = CoreGrowthMultiplier,
                OverchargeFatigue = OverchargeFatigue,
                UnderchargeFatigue = UnderchargeFatigue,
                CreatedAt = CreatedAt
            };

            Cores.Add(primary);
            ActiveCoreId = primary.Id;
            return primary;
        }

        var active = ActiveCoreId.HasValue
            ? Cores.FirstOrDefault(c => c.Id == ActiveCoreId.Value)
            : null;

        if (active is null)
        {
            active = Cores.OrderBy(c => c.CoreIndex).First();
            ActiveCoreId = active.Id;
        }

        return active;
    }

    /// <summary>
    /// Mirrors the active core's values onto top-level character fields for backward-compatible summaries and SQL views.
    /// </summary>
    public void SyncMirrorsFromActiveCore()
    {
        var active = EnsureActiveCore();
        CoreAspect = active.GetDominantAspect();
        MadraCurrent = active.MadraCurrent;
        MadraMax = active.MadraMax;
        CoreDensity = active.CoreDensity;
        CoreSwingThreshold = active.CoreSwingThreshold;
        OverchargeLimitRatio = active.OverchargeLimitRatio;
        UnderchargeLimitRatio = active.UnderchargeLimitRatio;
        MadraRegenRate = active.MadraRegenRate;
        CycleEfficiencyMultiplier = active.CycleEfficiencyMultiplier;
        FocusEfficiencyMultiplier = active.FocusEfficiencyMultiplier;
        CoreGrowthMultiplier = active.CoreGrowthMultiplier;
        OverchargeFatigue = active.OverchargeFatigue;
        UnderchargeFatigue = active.UnderchargeFatigue;
    }

    /// <summary>
    /// Monotonically incremented optimistic concurrency token persisted to SQL.
    /// </summary>
    public int Version { get; set; } = 1;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Updated through the write-behind cache when the character enters, leaves, or interacts with the world.
    /// </summary>
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Creates an isolated copy so callers or persistence snapshots never share mutable references.
    /// </summary>
    public PlayerCharacter Clone() => new()
    {
        Id = Id,
        AccountId = AccountId,
        Name = Name,
        Stage = Stage,
        ZoneId = ZoneId,
        X = X,
        Y = Y,
        Z = Z,
        Health = Health,
        MaxHealth = MaxHealth,
        Hunger = Hunger,
        MaxHunger = MaxHunger,
        Thirst = Thirst,
        MaxThirst = MaxThirst,
        CoreAspect = CoreAspect,
        AttunementAspect = AttunementAspect,
        AttunementProgress = AttunementProgress,
        MadraCurrent = MadraCurrent,
        MadraMax = MadraMax,
        CoreDensity = CoreDensity,
        ChannelHeat = ChannelHeat,
        ResonanceSeed = ResonanceSeed,
        ClanId = ClanId,
        SchoolId = SchoolId,
        FactionReputationJson = FactionReputationJson,
        UnlockedTeachIdsJson = UnlockedTeachIdsJson,
        CoreSwingThreshold = CoreSwingThreshold,
        OverchargeLimitRatio = OverchargeLimitRatio,
        UnderchargeLimitRatio = UnderchargeLimitRatio,
        MadraRegenRate = MadraRegenRate,
        CycleEfficiencyMultiplier = CycleEfficiencyMultiplier,
        FocusEfficiencyMultiplier = FocusEfficiencyMultiplier,
        ChannelStrainMultiplier = ChannelStrainMultiplier,
        ChannelRecoveryRate = ChannelRecoveryRate,
        CoreGrowthMultiplier = CoreGrowthMultiplier,
        OverchargeFatigue = OverchargeFatigue,
        UnderchargeFatigue = UnderchargeFatigue,
        ActiveCoreId = ActiveCoreId,
        CoreSplitRetentionRatio = CoreSplitRetentionRatio,
        CoreSwitchStrainCost = CoreSwitchStrainCost,
        Cores = Cores.Select(c => c.Clone()).ToList(),
        Techniques = Techniques.Select(t => t.Clone()).ToList(),
        Skills = Skills.Select(s => s.Clone()).ToList(),
        DiscoveredRecipesJson = DiscoveredRecipesJson,
        DiscoveredTechniqueIdsJson = DiscoveredTechniqueIdsJson,
        DiscoveredRuneIdsJson = DiscoveredRuneIdsJson,
        DiscoveredCyclingIdsJson = DiscoveredCyclingIdsJson,
        QuestProgressJson = QuestProgressJson,
        Version = Version,
        CreatedAt = CreatedAt,
        LastSeenAt = LastSeenAt
    };
}
