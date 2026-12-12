using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Data-driven skill → attribute contributions and weapon-skill bindings.
/// Soft / climb-first: gains are modest at mid levels and approach <see cref="SkillStatGain.MaxAtLevelCap"/> near 100.
/// </summary>
public sealed record SkillStatGain(string AttributeId, float MaxAtLevelCap);

/// <summary>
/// Maps a weapon action / physical type onto a combat skill that receives XP and damage bonuses.
/// </summary>
public sealed record WeaponSkillBinding(
    string PhysicalDamageType,
    string SkillId,
    string SkillActionKind);

public static class SkillStatCatalog
{
    /// <summary>
    /// Per-skill attribute ceilings at skill level 100 (linear from level 1 = 0 contribution).
    /// Sacred Artist skill caps stay intentionally small so items/buffs remain the large lever.
    /// </summary>
    private static readonly Dictionary<string, SkillStatGain[]> GainsBySkill =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // --- Trade skills ---
            [SkillCatalog.Ids.Digging] =
            [
                new(AttributeIds.Constitution, 3f),
                new(AttributeIds.Strength, 2f)
            ],
            [SkillCatalog.Ids.Mining] =
            [
                new(AttributeIds.Strength, 5f),
                new(AttributeIds.Constitution, 3f),
                new(AttributeIds.ResistCrush, 2f)
            ],
            [SkillCatalog.Ids.Woodcutting] =
            [
                new(AttributeIds.Strength, 3f),
                new(AttributeIds.Dexterity, 2f)
            ],
            [SkillCatalog.Ids.Carpentry] =
            [
                new(AttributeIds.Dexterity, 8f),
                new(AttributeIds.Quickness, 2f)
            ],
            [SkillCatalog.Ids.FineCarpentry] =
            [
                new(AttributeIds.Dexterity, 5f),
                new(AttributeIds.Quickness, 2f)
            ],
            [SkillCatalog.Ids.Masonry] =
            [
                new(AttributeIds.Constitution, 5f),
                new(AttributeIds.Strength, 3f),
                new(AttributeIds.ResistCrush, 2f)
            ],
            [SkillCatalog.Ids.StoneCutting] =
            [
                new(AttributeIds.Dexterity, 4f),
                new(AttributeIds.Constitution, 2f)
            ],
            [SkillCatalog.Ids.Repairing] =
            [
                new(AttributeIds.Dexterity, 3f),
                new(AttributeIds.Constitution, 2f)
            ],
            [SkillCatalog.Ids.Blacksmithing] =
            [
                new(AttributeIds.Strength, 8f),
                new(AttributeIds.Constitution, 3f),
                new(AttributeIds.ResistSlash, 1f)
            ],
            [SkillCatalog.Ids.Farming] =
            [
                new(AttributeIds.Constitution, 2f),
                new(AttributeIds.Quickness, 2f)
            ],
            [SkillCatalog.Ids.Hunting] =
            [
                new(AttributeIds.Dexterity, 4f),
                new(AttributeIds.Strength, 2f)
            ],
            [SkillCatalog.Ids.Cooking] =
            [
                new(AttributeIds.Quickness, 3f),
                new(AttributeIds.Dexterity, 2f)
            ],
            [SkillCatalog.Ids.Alchemy] =
            [
                new(AttributeIds.Dexterity, 4f),
                new(AttributeIds.Constitution, 2f)
            ],
            [SkillCatalog.Ids.Trapping] =
            [
                new(AttributeIds.Dexterity, 4f),
                new(AttributeIds.Quickness, 2f)
            ],
            [SkillCatalog.Ids.Riding] =
            [
                new(AttributeIds.Quickness, 3f),
                new(AttributeIds.Constitution, 2f)
            ],
            [SkillCatalog.Ids.Tailoring] =
            [
                new(AttributeIds.Dexterity, 5f),
                new(AttributeIds.Quickness, 2f)
            ],

            // --- Combat skills ---
            [SkillCatalog.Ids.Fighting] =
            [
                new(AttributeIds.Strength, 4f),
                new(AttributeIds.Dexterity, 4f),
                new(AttributeIds.Quickness, 2f),
                new(AttributeIds.ResistSlash, 2f),
                new(AttributeIds.ResistCrush, 2f),
                new(AttributeIds.ResistThrust, 2f)
            ],
            [SkillCatalog.Ids.Swords] =
            [
                new(AttributeIds.Strength, 3f),
                new(AttributeIds.Dexterity, 4f),
                new(AttributeIds.ResistSlash, 3f)
            ],
            [SkillCatalog.Ids.Spears] =
            [
                new(AttributeIds.Dexterity, 4f),
                new(AttributeIds.Quickness, 3f),
                new(AttributeIds.ResistThrust, 3f)
            ],
            [SkillCatalog.Ids.Crushing] =
            [
                new(AttributeIds.Strength, 5f),
                new(AttributeIds.Constitution, 3f),
                new(AttributeIds.ResistCrush, 3f)
            ],
            [SkillCatalog.Ids.Bows] =
            [
                new(AttributeIds.Dexterity, 5f),
                new(AttributeIds.Quickness, 3f),
                new(AttributeIds.ResistThrust, 2f)
            ],

            // --- Sacred Artist skills (small skill ceilings; items/buffs are the large lever) ---
            [SkillCatalog.Ids.ManaManipulation] =
            [
                new(AttributeIds.ManaManipulation, 0.10f)
            ],
            [SkillCatalog.Ids.MadraRegen] =
            [
                new(AttributeIds.MadraRegen, 0.12f)
            ],
            [SkillCatalog.Ids.ChannelToughness] =
            [
                new(AttributeIds.ChannelToughness, 0.12f),
                new(AttributeIds.Constitution, 2f)
            ],
            [SkillCatalog.Ids.ChannelingPower] =
            [
                new(AttributeIds.ChannelingPower, 0.18f)
            ]
        };

    private static readonly WeaponSkillBinding[] WeaponBindings =
    [
        new(PhysicalDamageTypes.Slash, SkillCatalog.Ids.Swords, SkillActionKinds.WeaponSlash),
        new(PhysicalDamageTypes.Thrust, SkillCatalog.Ids.Spears, SkillActionKinds.WeaponThrust),
        new(PhysicalDamageTypes.Crush, SkillCatalog.Ids.Crushing, SkillActionKinds.WeaponCrush),
        new(PhysicalDamageTypes.Pierce, SkillCatalog.Ids.Bows, SkillActionKinds.WeaponPierce)
    ];

    private static readonly Dictionary<string, WeaponSkillBinding> WeaponByPhysicalType =
        WeaponBindings.ToDictionary(b => b.PhysicalDamageType, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<SkillStatGain> GetGains(string? skillId)
    {
        if (string.IsNullOrWhiteSpace(skillId) ||
            !GainsBySkill.TryGetValue(skillId.Trim(), out var gains))
        {
            return Array.Empty<SkillStatGain>();
        }

        return gains;
    }

    public static WeaponSkillBinding? GetWeaponBinding(string? physicalDamageType)
    {
        var type = PhysicalDamageTypes.NormalizeOrNull(physicalDamageType);
        if (type is null)
        {
            return null;
        }

        return WeaponByPhysicalType.TryGetValue(type, out var binding) ? binding : null;
    }

    public static IReadOnlyList<WeaponSkillBinding> AllWeaponBindings => WeaponBindings;

    /// <summary>
    /// Linear skill progress in [0,1] from level 1 → maxLevel.
    /// Soft climb: early levels contribute almost nothing; mastery is a long walk.
    /// </summary>
    public static float SkillProgress(float skillLevel, float maxLevel = 100f)
    {
        var max = MathF.Max(2f, maxLevel);
        return Math.Clamp((MathF.Max(1f, skillLevel) - 1f) / (max - 1f), 0f, 1f);
    }

    public static float Contribution(float skillLevel, float maxAtCap, float maxLevel = 100f) =>
        SkillProgress(skillLevel, maxLevel) * maxAtCap;
}
