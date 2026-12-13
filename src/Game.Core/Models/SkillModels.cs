namespace Game.Core.Models;

/// <summary>
/// Which gameplay levers a trade skill may influence. Individual skills opt in via <see cref="SkillDefinition.Effects"/>.
/// </summary>
[Flags]
public enum SkillEffectFlags
{
    None = 0,
    Speed = 1,
    Yield = 2,
    Quality = 4
}

/// <summary>
/// Stable action tags used by simulation code. Bindings in <see cref="Simulation.SkillCatalog"/> map these to primary skills
/// so adding or rearranging the tree does not require touching Dig/Mine/Repair call sites.
/// </summary>
public static class SkillActionKinds
{
    public const string Dig = "dig";
    public const string Raise = "raise";
    public const string Flatten = "flatten";
    public const string Mine = "mine";
    public const string FellTree = "fell-tree";
    public const string BreakRock = "break-rock";
    public const string BreakBush = "break-bush";
    public const string RepairWood = "repair-wood";
    public const string RepairStone = "repair-stone";
    public const string BuildWood = "build-wood";
    public const string BuildStone = "build-stone";
    public const string ProcessWood = "process-wood";
    public const string CraftWood = "craft-wood";
    public const string ProcessStone = "process-stone";
    public const string CraftStone = "craft-stone";
    public const string ProcessMetal = "process-metal";
    public const string CraftMetal = "craft-metal";
    public const string PlantSeed = "plant-seed";
    public const string Till = "till";
    public const string HarvestCrop = "harvest-crop";
    public const string ChopTree = "chop-tree";
    public const string Butcher = "butcher";
    public const string CraftFood = "craft-food";
    public const string CraftPotion = "craft-potion";
    public const string CraftCloth = "craft-cloth";
    public const string CraftRune = "craft-rune";
    public const string CraftSoulsmith = "craft-soulsmith";
    public const string SetTrap = "set-trap";
    public const string RideMount = "ride-mount";
    public const string CastTechnique = "cast-technique";
    public const string WeaveTechnique = "weave-technique";

    // Combat
    public const string WeaponSlash = "weapon-slash";
    public const string WeaponThrust = "weapon-thrust";
    public const string WeaponCrush = "weapon-crush";
    public const string WeaponPierce = "weapon-pierce";
    public const string MeleeHit = "melee-hit";

    // Sacred Artist practice (small skill gains; items/buffs dominate the same scales)
    public const string CycleMadra = "cycle-madra";
    public const string EndureStrain = "endure-strain";
    public const string ChannelTechnique = "channel-technique";
}

/// <summary>
/// Declarative skill node. The live tree is entirely data — add/reorder by editing <see cref="Simulation.SkillCatalog"/>.
/// </summary>
public sealed record SkillDefinition(
    string Id,
    string Name,
    string? ParentId,
    string Description,
    SkillEffectFlags Effects,
    float SoftGateLevel = 1f,
    /// <summary>When set, this skill stays hidden until the parent reaches this level (hard gate / long lines).</summary>
    float? RevealRequiresParentLevel = null,
    bool IsSacredArtsMirror = false,
    int SortOrder = 0);

/// <summary>
/// Maps a simulation action tag to the skill that receives most of the XP (parent gets a tunable share).
/// <paramref name="DefaultCastSeconds"/> is the labor wind-up before skill Speed scaling and per-skill
/// <c>SkillTune:*:BaseCastSeconds</c> overrides (0 = not a timed labor action / use caller default).
/// </summary>
public sealed record SkillActionBinding(
    string ActionKind,
    string PrimarySkillId,
    float Difficulty = 1f,
    float DefaultCastSeconds = 0f);

/// <summary>
/// Per-character progress for one catalog skill (Wurm-style 1–100 continuous value).
/// </summary>
public sealed class PlayerSkill
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid CharacterId { get; set; }

    /// <summary>Catalog skill id (e.g. <c>woodcutting</c>), not a SQL FK — definitions live in code for easy rearrange.</summary>
    public string SkillId { get; set; } = string.Empty;

    /// <summary>Current skill level in [1, MaxLevel].</summary>
    public float Value { get; set; } = 1f;

    /// <summary>Progress toward the next whole level (0..XpToNext).</summary>
    public float Experience { get; set; } = 0f;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public PlayerSkill Clone() => new()
    {
        Id = Id,
        CharacterId = CharacterId,
        SkillId = SkillId,
        Value = Value,
        Experience = Experience,
        UpdatedAt = UpdatedAt
    };
}
