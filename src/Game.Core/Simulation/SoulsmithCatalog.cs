using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Soulsmithing MVP: technique forms from kills, dead matter, compatible madra gems,
/// linking runes → tools/weapons (technique-bearing), prosthetics, and construct pets.
/// Tamed sacred beasts share the same PackAnimal companion follow path.
/// </summary>
public static class SoulsmithCatalog
{
    // --- Materials ---
    public const string RemnantBoneId = "remnant-bone";
    public const string SpiritIronShardId = "spirit-iron-shard";
    public const string MadraGemPureId = "madra-gem-pure";
    public const string MadraGemFireId = "madra-gem-fire";
    public const string MadraGemWindId = "madra-gem-wind";
    public const string MadraGemEarthId = "madra-gem-earth";
    public const string MadraGemLifeId = "madra-gem-life";

    // --- Forms (kill loot) ---
    public const string FormFireStrikerId = "form-fire-striker";
    public const string FormWindEnforcerId = "form-wind-enforcer";
    public const string FormEarthForgerId = "form-earth-forger";

    // --- Products ---
    public const string EmberformCleaverId = "soulforge-emberform-cleaver";
    public const string GaleStepBootsId = "soulforge-gale-step-boots";
    public const string StonebulwarkShieldId = "soulforge-stonebulwark-orb";
    public const string ProstheticIronArmId = "prosthetic-iron-arm";
    public const string ProstheticCopperEyeId = "prosthetic-copper-eye";
    public const string SoulforgedHoundCoreId = "soulforge-hound-core";

    // --- Body-slot unlock teach keys (UnlockedTeachIdsJson) ---
    public const string UnlockProstheticArmTeachId = "body-slot-prosthetic-arm";
    public const string UnlockProstheticEyeTeachId = "body-slot-prosthetic-eye";

    // --- Pet / companion profiles ---
    public const string SoulConstructHoundProfile = HaulerMobilityProfiles.SoulConstructHound;
    public const string TamedWindFoxProfile = HaulerMobilityProfiles.TamedWindFox;

    public sealed record FormBinding(
        string FormItemId,
        string TechniqueAspect,
        string TechniqueType,
        string DisplayTechniqueName,
        string CompatibleGemId);

    public sealed record GemAspect(string ItemId, string Aspect);

    private static readonly FormBinding[] Forms =
    [
        new(FormFireStrikerId, AuraAspects.Fire, TechniqueTypes.Striker, "Ember Lance", MadraGemFireId),
        new(FormWindEnforcerId, AuraAspects.Wind, TechniqueTypes.Enforcer, "Gale Step", MadraGemWindId),
        new(FormEarthForgerId, AuraAspects.Earth, TechniqueTypes.Forger, "Stone Bulwark", MadraGemEarthId)
    ];

    private static readonly GemAspect[] Gems =
    [
        new(MadraGemPureId, AuraAspects.Pure),
        new(MadraGemFireId, AuraAspects.Fire),
        new(MadraGemWindId, AuraAspects.Wind),
        new(MadraGemEarthId, AuraAspects.Earth),
        new(MadraGemLifeId, AuraAspects.Life)
    ];

    private static readonly Dictionary<string, FormBinding> FormsById =
        Forms.ToDictionary(f => f.FormItemId, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> GemAspectById =
        Gems.ToDictionary(g => g.ItemId, g => g.Aspect, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<FormBinding> AllForms => Forms;

    public static FormBinding? GetForm(string? formItemId) =>
        !string.IsNullOrWhiteSpace(formItemId) && FormsById.TryGetValue(formItemId.Trim(), out var f) ? f : null;

    public static string? GetGemAspect(string? gemItemId) =>
        !string.IsNullOrWhiteSpace(gemItemId) && GemAspectById.TryGetValue(gemItemId.Trim(), out var a) ? a : null;

    public static bool IsCompatibleGem(string formItemId, string gemItemId)
    {
        var form = GetForm(formItemId);
        if (form is null)
        {
            return false;
        }

        var aspect = GetGemAspect(gemItemId);
        if (aspect is null)
        {
            return false;
        }

        // Pure gems dilute any form; matching aspect binds cleanly.
        return string.Equals(aspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase)
               || string.Equals(aspect, form.TechniqueAspect, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsSoulforgedWeapon(string? itemId) =>
        string.Equals(itemId, EmberformCleaverId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(itemId, GaleStepBootsId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(itemId, StonebulwarkShieldId, StringComparison.OrdinalIgnoreCase);

    public static bool IsProstheticItem(string? itemId) =>
        string.Equals(itemId, ProstheticIronArmId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(itemId, ProstheticCopperEyeId, StringComparison.OrdinalIgnoreCase);

    public static bool IsCompanionCoreItem(string? itemId) =>
        string.Equals(itemId, SoulforgedHoundCoreId, StringComparison.OrdinalIgnoreCase);

    public static bool HasProstheticSlotUnlocked(PlayerCharacter character, string equipSlot)
    {
        var unlocked = DiscoveryArts.ParseIds(character.UnlockedTeachIdsJson);
        if (string.Equals(equipSlot, EquipSlots.ProstheticArm, StringComparison.OrdinalIgnoreCase))
        {
            return unlocked.Contains(UnlockProstheticArmTeachId);
        }

        if (string.Equals(equipSlot, EquipSlots.ProstheticEye, StringComparison.OrdinalIgnoreCase))
        {
            return unlocked.Contains(UnlockProstheticEyeTeachId);
        }

        return false;
    }

    public static bool TryUnlockProstheticSlot(PlayerCharacter character, string teachId)
    {
        if (!string.Equals(teachId, UnlockProstheticArmTeachId, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(teachId, UnlockProstheticEyeTeachId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return FactionReputationRules.TryAddTeachUnlock(character, teachId);
    }

    public static InventoryContainer CreateSoulConstructCompanion(
        Guid ownerCharacterId,
        string zoneId,
        float x,
        float y,
        float z,
        string haulerProfile = SoulConstructHoundProfile,
        string? name = null)
    {
        var profile = HaulerMobilityProfiles.Normalize(haulerProfile);
        var (slots, weight, bulk, display) = profile switch
        {
            HaulerMobilityProfiles.TamedWindFox => (4, 35f, 8, "Wind Fox Companion"),
            _ => (5, 45f, 10, "Soulforged Hound")
        };

        return new InventoryContainer
        {
            Id = Guid.NewGuid(),
            OwnerCharacterId = ownerCharacterId,
            ContainerType = ContainerTypes.PackAnimal,
            Name = string.IsNullOrWhiteSpace(name) ? display : name.Trim(),
            MaxSlots = slots,
            MaxWeight = weight,
            MaxItemBulk = bulk,
            IsStealable = false,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = true,
            HaulerProfile = profile,
            ZoneId = zoneId,
            X = x,
            Y = y,
            Z = z,
            UpdatedAt = DateTime.UtcNow
        };
    }

    public static bool IsCombatCompanionProfile(string? haulerProfile)
    {
        var p = HaulerMobilityProfiles.Normalize(haulerProfile);
        return string.Equals(p, HaulerMobilityProfiles.SoulConstructHound, StringComparison.OrdinalIgnoreCase)
               || string.Equals(p, HaulerMobilityProfiles.TamedWindFox, StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<ItemDefinition> BuildItemDefinitions()
    {
        var list = new List<ItemDefinition>
        {
            Mat(RemnantBoneId, "Remnant Bone", "Dead matter steeped in leftover madra. Soulsmith feedstock.", "🦴", "#d6d3d1"),
            Mat(SpiritIronShardId, "Spirit-Iron Shard", "Metal that remembers a sacred artist's will.", "⚒", "#94a3b8"),
            Gem(MadraGemPureId, "Pure Madra Gem", AuraAspects.Pure, "#e2e8f0"),
            Gem(MadraGemFireId, "Fire Madra Gem", AuraAspects.Fire, "#f97316"),
            Gem(MadraGemWindId, "Wind Madra Gem", AuraAspects.Wind, "#67e8f9"),
            Gem(MadraGemEarthId, "Earth Madra Gem", AuraAspects.Earth, "#a3e635"),
            Gem(MadraGemLifeId, "Life Madra Gem", AuraAspects.Life, "#4ade80"),
            Form(FormFireStrikerId, "Fire Striker Form", "Technique form peeled from a kill — Ember Lance memory."),
            Form(FormWindEnforcerId, "Wind Enforcer Form", "Technique form — Gale Step memory."),
            Form(FormEarthForgerId, "Earth Forger Form", "Technique form — Stone Bulwark memory."),
            new ItemDefinition
            {
                Id = EmberformCleaverId,
                Name = "Emberform Cleaver",
                Description = "Soulforged cleaver carrying Ember Lance Fire Madra — usable even if you never learned the Path.",
                Category = "Weapon",
                SizeCategory = ItemSizeCategories.Medium,
                Bulk = 6,
                Weight = 3.2f,
                MaxStack = 1,
                IconGlyph = "⚔",
                ColorHex = "#ea580c",
                EquipSlot = EquipSlots.Weapon,
                ActionsJson = """[{"id":"slash","label":"Cleaver Slash","kind":"Attack","power":1.15,"range":1.6,"aspect":"Fire","cooldownSeconds":0.85,"castSeconds":0},{"id":"ember-lance","label":"Ember Lance","kind":"Attack","power":1.35,"range":5.5,"aspect":"Fire","cooldownSeconds":1.4,"castSeconds":0.2}]"""
            },
            new ItemDefinition
            {
                Id = GaleStepBootsId,
                Name = "Gale-Step Boots",
                Description = "Soulforged boots echoing Wind Enforcer speed. Technique memory without personal binding.",
                Category = "Armor",
                SizeCategory = ItemSizeCategories.Medium,
                Bulk = 4,
                Weight = 1.8f,
                MaxStack = 1,
                IconGlyph = "👢",
                ColorHex = "#22d3ee",
                EquipSlot = EquipSlots.Boots,
                ActionsJson = "[]"
            },
            new ItemDefinition
            {
                Id = StonebulwarkShieldId,
                Name = "Stonebulwark Orb",
                Description = "Soulforged Earth Forger construct-seed. Alternate madra shell for defense.",
                Category = "Weapon",
                SizeCategory = ItemSizeCategories.Medium,
                Bulk = 5,
                Weight = 2.6f,
                MaxStack = 1,
                IconGlyph = "⬡",
                ColorHex = "#84cc16",
                EquipSlot = EquipSlots.Weapon,
                ActionsJson = """[{"id":"crush","label":"Bulwark Bash","kind":"Attack","power":1.05,"range":1.4,"aspect":"Earth","cooldownSeconds":0.9,"castSeconds":0}]"""
            },
            new ItemDefinition
            {
                Id = ProstheticIronArmId,
                Name = "Iron Remnant Arm",
                Description = "Soulsmith prosthetic arm. Hidden body slot — unlock after losing a limb (quest).",
                Category = "Prosthetic",
                SizeCategory = ItemSizeCategories.Medium,
                Bulk = 5,
                Weight = 4.0f,
                MaxStack = 1,
                IconGlyph = "🦾",
                ColorHex = "#64748b",
                EquipSlot = EquipSlots.ProstheticArm,
                ActionsJson = "[]"
            },
            new ItemDefinition
            {
                Id = ProstheticCopperEyeId,
                Name = "Copper Sight Eye",
                Description = "Soulsmith prosthetic eye. Hidden body slot — quest unlock, then improve via soulsmithing.",
                Category = "Prosthetic",
                SizeCategory = ItemSizeCategories.Small,
                Bulk = 2,
                Weight = 0.6f,
                MaxStack = 1,
                IconGlyph = "👁",
                ColorHex = "#f59e0b",
                EquipSlot = EquipSlots.ProstheticEye,
                ActionsJson = "[]"
            },
            new ItemDefinition
            {
                Id = SoulforgedHoundCoreId,
                Name = "Soulforged Hound Core",
                Description = "Use to awaken a construct hound companion — carries cargo and harries foes beside you.",
                Category = "Companion",
                SizeCategory = ItemSizeCategories.Small,
                Bulk = 3,
                Weight = 1.5f,
                MaxStack = 1,
                IconGlyph = "🐕",
                ColorHex = "#c084fc",
                HealHealth = 0f,
                RestoreMadra = 0f
            },
            Mat("beast-treat", "Beast Treat", "Dried meat laced with mild Life Madra. Sacred beasts sometimes accept this gift.", "🍖", "#fb7185")
        };

        return list;
    }

    private static ItemDefinition Mat(string id, string name, string description, string glyph, string color) => new()
    {
        Id = id,
        Name = name,
        Description = description,
        Category = "Material",
        SizeCategory = ItemSizeCategories.Small,
        Bulk = 2,
        Weight = 0.8f,
        MaxStack = 25,
        IconGlyph = glyph,
        ColorHex = color
    };

    private static ItemDefinition Gem(string id, string name, string aspect, string color) => new()
    {
        Id = id,
        Name = name,
        Description = $"Condensed {aspect} Madra. Must match (or Pure-dilute) a technique form for soulsmithing.",
        Category = "Gem",
        SizeCategory = ItemSizeCategories.Tiny,
        Bulk = 1,
        Weight = 0.25f,
        MaxStack = 15,
        EmittedAuraAspect = aspect,
        EmittedAuraStrength = 0.35f,
        IconGlyph = "◆",
        ColorHex = color
    };

    private static ItemDefinition Form(string id, string name, string description) => new()
    {
        Id = id,
        Name = name,
        Description = description,
        Category = "Form",
        SizeCategory = ItemSizeCategories.Tiny,
        Bulk = 1,
        Weight = 0.15f,
        MaxStack = 10,
        IconGlyph = "✧",
        ColorHex = "#e879f9"
    };
}
