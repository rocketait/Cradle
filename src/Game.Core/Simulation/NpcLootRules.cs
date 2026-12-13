using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Modest kill-loot tables for starter NPCs / vermin. Climb-first — not a pinata.
/// Deterministic from <see cref="NpcActor.Id"/> so tests and playtest feel stable.
/// </summary>
public static class NpcLootRules
{
    public readonly record struct KillDrop(string ItemId, int Quantity);

    /// <summary>
    /// Returns loot for a defeated NPC. Empty for peaceful citizens (no murder farming).
    /// </summary>
    public static IReadOnlyList<KillDrop> GetKillDrops(NpcActor npc)
    {
        ArgumentNullException.ThrowIfNull(npc);

        if (string.Equals(npc.Role, NpcRoles.Vermin, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(npc.TemplateId, NpcCatalog.ValleyRatTemplate, StringComparison.OrdinalIgnoreCase))
        {
            return BuildVerminDrops(npc.Id);
        }

        if (string.Equals(npc.Role, NpcRoles.SacredBeast, StringComparison.OrdinalIgnoreCase))
        {
            return BuildSacredBeastDrops(npc);
        }

        if (string.Equals(npc.Role, NpcRoles.Guard, StringComparison.OrdinalIgnoreCase))
        {
            // Light scavenged scales — guards are tough, not loot pinatas.
            return [new KillDrop(ShopCatalog.CurrencyItemId, 1)];
        }

        // Villagers / farmers / crafters / merchants: no combat loot.
        return [];
    }

    private static IReadOnlyList<KillDrop> BuildVerminDrops(Guid npcId)
    {
        // Stable roll 0–99 from Guid bytes.
        var roll = StableRoll(npcId);
        var drops = new List<KillDrop>(3)
        {
            // Always a scrap of meat — butchering carcasses stay a separate future loop.
            new(ResourceDropRules.RawMeatId, 1)
        };

        if (roll < 35)
        {
            drops.Add(new KillDrop(ResourceDropRules.PlantFiberId, 1));
        }

        if (roll < 12)
        {
            drops.Add(new KillDrop(ResourceDropRules.AnimalHideId, 1));
        }

        // Rare soulsmith scraps — climb-first, not a pinata.
        if (roll < 8)
        {
            drops.Add(new KillDrop(SoulsmithCatalog.RemnantBoneId, 1));
        }

        if (roll < 4)
        {
            drops.Add(new KillDrop(SoulsmithCatalog.FormFireStrikerId, 1));
        }

        return drops;
    }

    private static IReadOnlyList<KillDrop> BuildSacredBeastDrops(NpcActor npc)
    {
        var roll = StableRoll(npc.Id);
        var drops = new List<KillDrop>(4)
        {
            new(ResourceDropRules.RawMeatId, 1),
            new(SoulsmithCatalog.RemnantBoneId, 1)
        };

        if (roll < 40)
        {
            drops.Add(new KillDrop(SoulsmithCatalog.SpiritIronShardId, 1));
        }

        if (string.Equals(npc.TemplateId, SacredBeastCatalog.WindFoxTemplate, StringComparison.OrdinalIgnoreCase))
        {
            if (roll < 55)
            {
                drops.Add(new KillDrop(SoulsmithCatalog.FormWindEnforcerId, 1));
            }

            if (roll < 25)
            {
                drops.Add(new KillDrop(SoulsmithCatalog.MadraGemWindId, 1));
            }
        }
        else if (string.Equals(npc.TemplateId, SacredBeastCatalog.StoneLizardTemplate, StringComparison.OrdinalIgnoreCase))
        {
            if (roll < 55)
            {
                drops.Add(new KillDrop(SoulsmithCatalog.FormEarthForgerId, 1));
            }

            if (roll < 25)
            {
                drops.Add(new KillDrop(SoulsmithCatalog.MadraGemEarthId, 1));
            }
        }

        return drops;
    }

    /// <summary>0–99 inclusive, stable across process runs for a given NPC id.</summary>
    public static int StableRoll(Guid id)
    {
        var bytes = id.ToByteArray();
        var h = 2166136261u;
        foreach (var b in bytes)
        {
            h ^= b;
            h *= 16777619u;
        }

        return (int)(h % 100u);
    }
}
