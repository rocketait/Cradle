using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Single source of truth for the mundane / Sacred-Arts-mirror skill tree and action bindings.
/// Add or rearrange skills here only — simulation call sites use <see cref="SkillActionKinds"/> tags.
/// </summary>
public static class SkillCatalog
{
    public static class Ids
    {
        public const string Digging = "digging";
        public const string Mining = "mining";
        public const string Woodcutting = "woodcutting";
        public const string Carpentry = "carpentry";
        public const string FineCarpentry = "fine-carpentry";
        public const string Masonry = "masonry";
        public const string StoneCutting = "stone-cutting";
        public const string Repairing = "repairing";
        public const string Blacksmithing = "blacksmithing";
        public const string Soulsmithing = "soulsmithing";
        public const string Farming = "farming";
        public const string Hunting = "hunting";
        public const string Cooking = "cooking";
        public const string Alchemy = "alchemy";
        public const string Trapping = "trapping";
        public const string Riding = "riding";
        public const string Tailoring = "tailoring";
        public const string ManaManipulation = "mana-manipulation";
        public const string RuneCrafting = "rune-crafting";

        // Combat
        public const string Fighting = "fighting";
        public const string Swords = "swords";
        public const string Spears = "spears";
        public const string Crushing = "crushing";
        public const string Bows = "bows";

        // Sacred Artist (practice scales — small from XP; larger from items/buffs later)
        public const string MadraRegen = "madra-regen";
        public const string ChannelToughness = "channel-toughness";
        public const string ChannelingPower = "channeling-power";
    }

    private static readonly SkillDefinition[] Definitions =
    [
        new(Ids.Digging, "Digging", null,
            "Moving earth with shovels: Dig, Raise, and Flatten.",
            SkillEffectFlags.Speed | SkillEffectFlags.Yield, SoftGateLevel: 1f, SortOrder: 10),
        new(Ids.Mining, "Mining", Ids.Digging,
            "Breaking rock and stone with picks and Earth Madra.",
            SkillEffectFlags.Speed | SkillEffectFlags.Yield | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 20),

        new(Ids.Woodcutting, "Woodcutting", null,
            "Felling trees and brush for timber and fiber.",
            SkillEffectFlags.Speed | SkillEffectFlags.Yield, SoftGateLevel: 1f, SortOrder: 30),
        new(Ids.Carpentry, "Carpentry", Ids.Woodcutting,
            "Building and shaping wooden structures.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 40),
        new(Ids.FineCarpentry, "Fine Carpentry", Ids.Carpentry,
            "Intricate woodwork unlocked deeper in the carpentry line.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 5f,
            RevealRequiresParentLevel: 20f, SortOrder: 50),

        new(Ids.Masonry, "Masonry", null,
            "Raising stone walls and floors from Rough Stone.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 60),
        new(Ids.StoneCutting, "Stone Cutting", Ids.Masonry,
            "Precision stone work further down the masonry line.",
            SkillEffectFlags.Speed | SkillEffectFlags.Yield | SkillEffectFlags.Quality, SoftGateLevel: 5f,
            RevealRequiresParentLevel: 15f, SortOrder: 70),

        new(Ids.Repairing, "Repairing", null,
            "Mending damaged structures with hammer and materials.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 80),

        new(Ids.Blacksmithing, "Blacksmithing", Ids.Mining,
            "Forging tools and shaping scrap metal. Mundane crafts only — not Soulsmithing.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 90),
        new(Ids.Soulsmithing, "Soulsmithing", Ids.Blacksmithing,
            "Binding technique forms, dead matter, and madra gems into tools, prosthetics, and construct pets.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 3f,
            RevealRequiresParentLevel: 5f, SortOrder: 92),

        new(Ids.Farming, "Farming", Ids.Digging,
            "Planting seeds, tilling soil, and reaping grain. Soft gates planting casts; does not rewrite cultivation.",
            SkillEffectFlags.Speed | SkillEffectFlags.Yield, SoftGateLevel: 1f, SortOrder: 95),
        new(Ids.Hunting, "Hunting", null,
            "Field dressing and butchering game. Animals and sacred beasts come later — the knife and skill exist now.",
            SkillEffectFlags.Speed | SkillEffectFlags.Yield | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 100),
        new(Ids.Cooking, "Cooking", Ids.Farming,
            "Mundane meals from grain, meat, and compost-fed kitchens. Soft gates only — not Sacred Arts elixirs.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 102),
        new(Ids.Alchemy, "Alchemy", Ids.Farming,
            "Simple tonics and herb work. Soft gates; hidden recipes stay discovery-first. Not Soulsmithing.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 3f,
            RevealRequiresParentLevel: 8f, SortOrder: 104),
        new(Ids.Trapping, "Trapping", Ids.Hunting,
            "Snares and cages for small game. Soft gates; catch loop expands later.",
            SkillEffectFlags.Speed | SkillEffectFlags.Yield, SoftGateLevel: 1f, SortOrder: 106),
        new(Ids.Riding, "Riding", Ids.Farming,
            "Bridle and saddle work with livestock. Shared hauler follow — full mounts come later.",
            SkillEffectFlags.Speed, SoftGateLevel: 1f, SortOrder: 108),
        new(Ids.Tailoring, "Tailoring", Ids.Farming,
            "Needle, thread, and hide into cloaks and soft armor. Mundane cloth — not soulforged.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 109),

        // Combat — soft gates; parent Fighting shares XP from weapon lines.
        new(Ids.Fighting, "Fighting", null,
            "General martial practice. Feeds from every weapon hit and soft-gates deeper weapon lines.",
            SkillEffectFlags.None, SoftGateLevel: 1f, SortOrder: 110),
        new(Ids.Swords, "Swords", Ids.Fighting,
            "Edge weapons: slash damage and slash resilience.",
            SkillEffectFlags.None, SoftGateLevel: 1f, SortOrder: 120),
        new(Ids.Spears, "Spears", Ids.Fighting,
            "Reach weapons: thrust damage and thrust resilience.",
            SkillEffectFlags.None, SoftGateLevel: 1f, SortOrder: 130),
        new(Ids.Crushing, "Crushing", Ids.Fighting,
            "Blunt weapons: crush damage and crush resilience.",
            SkillEffectFlags.None, SoftGateLevel: 5f, RevealRequiresParentLevel: 10f, SortOrder: 140),
        new(Ids.Bows, "Bows", Ids.Fighting,
            "Ranged pierce: bows, crossbows, and thrown blades.",
            SkillEffectFlags.None, SoftGateLevel: 1f, SortOrder: 145),

        // Sacred Artist practice skills — small combat-scale gains from actions; items/buffs remain the large lever.
        // Mana Manipulation stays a soft mirror for settling techniques; Channeling Power is the cast-strength scale.
        new(Ids.ManaManipulation, "Mana Manipulation", null,
            "How readily you settle new techniques into your spirit. Soft Madra-cost relief only — does not rewrite technique tables.",
            SkillEffectFlags.None, SoftGateLevel: 1f, IsSacredArtsMirror: true, SortOrder: 200),
        new(Ids.RuneCrafting, "Rune Crafting", Ids.ManaManipulation,
            "Drawing madra glyphs on a flat plate — keep-away, straighten, linking seals for soulsmithing.",
            SkillEffectFlags.Speed | SkillEffectFlags.Quality, SoftGateLevel: 1f, SortOrder: 205),
        new(Ids.MadraRegen, "Madra Regen", null,
            "Passive core recovery from cycling practice. Small skill ceiling — Wellspring and elixirs matter more.",
            SkillEffectFlags.None, SoftGateLevel: 1f, SortOrder: 210),
        new(Ids.ChannelToughness, "Channel Toughness", null,
            "Hardening spirit channels against strain. Grows slowly by enduring heat; gear and Iron Bodies will dominate later.",
            SkillEffectFlags.None, SoftGateLevel: 1f, SortOrder: 220),
        new(Ids.ChannelingPower, "Channeling Power", null,
            "How hard techniques strike when you commit Madra. Gains when casting; items and Enforcer buffs amplify further.",
            SkillEffectFlags.None, SoftGateLevel: 1f, SortOrder: 230)
    ];

    private static readonly SkillActionBinding[] ActionBindings =
    [
        new(SkillActionKinds.Dig, Ids.Digging, Difficulty: 1f, DefaultCastSeconds: 1.4f),
        new(SkillActionKinds.Raise, Ids.Digging, Difficulty: 1f, DefaultCastSeconds: 1.4f),
        new(SkillActionKinds.Flatten, Ids.Digging, Difficulty: 1.1f, DefaultCastSeconds: 1.8f),
        new(SkillActionKinds.Mine, Ids.Mining, Difficulty: 1.2f, DefaultCastSeconds: 0.8f),
        new(SkillActionKinds.BreakRock, Ids.Mining, Difficulty: 1.15f),
        new(SkillActionKinds.FellTree, Ids.Woodcutting, Difficulty: 1.1f),
        new(SkillActionKinds.BreakBush, Ids.Woodcutting, Difficulty: 0.7f),
        new(SkillActionKinds.BuildWood, Ids.Carpentry, Difficulty: 1.25f, DefaultCastSeconds: 2.5f),
        new(SkillActionKinds.BuildStone, Ids.Masonry, Difficulty: 1.25f, DefaultCastSeconds: 2.5f),
        new(SkillActionKinds.ProcessWood, Ids.Carpentry, Difficulty: 1.05f, DefaultCastSeconds: 2.2f),
        new(SkillActionKinds.CraftWood, Ids.Carpentry, Difficulty: 1.2f, DefaultCastSeconds: 2.8f),
        new(SkillActionKinds.ProcessStone, Ids.StoneCutting, Difficulty: 1.1f, DefaultCastSeconds: 2.4f),
        new(SkillActionKinds.CraftStone, Ids.Masonry, Difficulty: 1.2f, DefaultCastSeconds: 2.8f),
        new(SkillActionKinds.ProcessMetal, Ids.Blacksmithing, Difficulty: 1.15f, DefaultCastSeconds: 3f),
        new(SkillActionKinds.CraftMetal, Ids.Blacksmithing, Difficulty: 1.25f, DefaultCastSeconds: 3.5f),
        new(SkillActionKinds.PlantSeed, Ids.Farming, Difficulty: 1.0f, DefaultCastSeconds: FloraCatalog.PlantCastSeconds),
        new(SkillActionKinds.Till, Ids.Farming, Difficulty: 1.0f, DefaultCastSeconds: 1.5f),
        new(SkillActionKinds.HarvestCrop, Ids.Farming, Difficulty: 1.05f, DefaultCastSeconds: 1.8f),
        new(SkillActionKinds.ChopTree, Ids.Woodcutting, Difficulty: 1.05f),
        new(SkillActionKinds.Butcher, Ids.Hunting, Difficulty: 1.1f, DefaultCastSeconds: 2.2f),
        new(SkillActionKinds.CraftFood, Ids.Cooking, Difficulty: 1.15f, DefaultCastSeconds: 3.2f),
        new(SkillActionKinds.CraftPotion, Ids.Alchemy, Difficulty: 1.25f, DefaultCastSeconds: 3.6f),
        new(SkillActionKinds.CraftCloth, Ids.Tailoring, Difficulty: 1.2f, DefaultCastSeconds: 3.4f),
        new(SkillActionKinds.CraftRune, Ids.RuneCrafting, Difficulty: 1.15f, DefaultCastSeconds: 2.8f),
        new(SkillActionKinds.CraftSoulsmith, Ids.Soulsmithing, Difficulty: 1.35f, DefaultCastSeconds: 4.2f),
        new(SkillActionKinds.SetTrap, Ids.Trapping, Difficulty: 1.1f, DefaultCastSeconds: 2.4f),
        new(SkillActionKinds.RideMount, Ids.Riding, Difficulty: 1.05f, DefaultCastSeconds: 1.8f),
        new(SkillActionKinds.RepairWood, Ids.Repairing, Difficulty: 1.1f, DefaultCastSeconds: ResourceDropRules.DefaultRepairCastSeconds),
        new(SkillActionKinds.RepairStone, Ids.Repairing, Difficulty: 1.15f, DefaultCastSeconds: ResourceDropRules.DefaultRepairCastSeconds),
        new(SkillActionKinds.CastTechnique, Ids.ManaManipulation, Difficulty: 0.85f),
        new(SkillActionKinds.WeaveTechnique, Ids.ManaManipulation, Difficulty: 1.4f),
        new(SkillActionKinds.WeaponSlash, Ids.Swords, Difficulty: 1.05f),
        new(SkillActionKinds.WeaponThrust, Ids.Spears, Difficulty: 1.05f),
        new(SkillActionKinds.WeaponCrush, Ids.Crushing, Difficulty: 1.1f),
        new(SkillActionKinds.WeaponPierce, Ids.Bows, Difficulty: 1.08f),
        new(SkillActionKinds.MeleeHit, Ids.Fighting, Difficulty: 0.55f),
        new(SkillActionKinds.CycleMadra, Ids.MadraRegen, Difficulty: 0.35f),
        new(SkillActionKinds.EndureStrain, Ids.ChannelToughness, Difficulty: 0.55f),
        new(SkillActionKinds.ChannelTechnique, Ids.ChannelingPower, Difficulty: 0.90f)
    ];

    private static readonly Dictionary<string, SkillDefinition> ById =
        Definitions.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, SkillActionBinding> BindingByAction =
        ActionBindings.ToDictionary(b => b.ActionKind, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<SkillDefinition> AllDefinitions => Definitions;

    public static IReadOnlyList<SkillActionBinding> AllActionBindings => ActionBindings;

    public static SkillDefinition? GetDefinition(string? skillId) =>
        !string.IsNullOrWhiteSpace(skillId) && ById.TryGetValue(skillId.Trim(), out var def) ? def : null;

    public static SkillActionBinding? GetActionBinding(string? actionKind) =>
        !string.IsNullOrWhiteSpace(actionKind) && BindingByAction.TryGetValue(actionKind.Trim(), out var b) ? b : null;

    public static string? GetParentId(string skillId) => GetDefinition(skillId)?.ParentId;

    /// <summary>
    /// Catalog default cast length for a <see cref="SkillActionKinds"/> tag (before skill Speed / per-skill overrides).
    /// Returns null when the binding has no timed labor default.
    /// </summary>
    public static float? GetDefaultCastSeconds(string? actionKind)
    {
        var binding = GetActionBinding(actionKind);
        if (binding is null || binding.DefaultCastSeconds <= 0.05f)
        {
            return null;
        }

        return binding.DefaultCastSeconds;
    }

    /// <summary>
    /// Maps equipped-tool <see cref="ItemActionKinds"/> to the XP / cast tag used by <see cref="SkillRules"/>.
    /// Instant Attack has no skill tag here (harvest XP uses destruction tags instead).
    /// </summary>
    public static string? SkillActionForItemAction(string? itemActionKind) =>
        ItemActionKinds.Normalize(itemActionKind) switch
        {
            ItemActionKinds.Dig => SkillActionKinds.Dig,
            ItemActionKinds.Raise => SkillActionKinds.Raise,
            ItemActionKinds.Flatten => SkillActionKinds.Flatten,
            ItemActionKinds.Mine => SkillActionKinds.Mine,
            ItemActionKinds.Chop => SkillActionKinds.ChopTree,
            ItemActionKinds.Till => SkillActionKinds.Till,
            ItemActionKinds.Harvest => SkillActionKinds.HarvestCrop,
            ItemActionKinds.Butcher => SkillActionKinds.Butcher,
            _ => null
        };

    /// <summary>
    /// Ensures every catalog skill has a <see cref="PlayerSkill"/> row (lazy create at 1.0).
    /// </summary>
    public static void EnsurePlayerSkills(PlayerCharacter character)
    {
        ArgumentNullException.ThrowIfNull(character);
        character.Skills ??= new List<PlayerSkill>();

        var existing = character.Skills
            .Where(s => !string.IsNullOrWhiteSpace(s.SkillId))
            .GroupBy(s => s.SkillId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var now = DateTime.UtcNow;
        foreach (var def in Definitions)
        {
            if (existing.ContainsKey(def.Id))
            {
                continue;
            }

            character.Skills.Add(new PlayerSkill
            {
                Id = Guid.NewGuid(),
                CharacterId = character.Id,
                SkillId = def.Id,
                Value = 1f,
                Experience = 0f,
                UpdatedAt = now
            });
        }
    }

    public static PlayerSkill GetOrCreate(PlayerCharacter character, string skillId)
    {
        EnsurePlayerSkills(character);
        var match = character.Skills.FirstOrDefault(s =>
            string.Equals(s.SkillId, skillId, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return match;
        }

        var created = new PlayerSkill
        {
            Id = Guid.NewGuid(),
            CharacterId = character.Id,
            SkillId = skillId,
            Value = 1f,
            Experience = 0f,
            UpdatedAt = DateTime.UtcNow
        };
        character.Skills.Add(created);
        return created;
    }
}
