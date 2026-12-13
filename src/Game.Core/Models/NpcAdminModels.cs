namespace Game.Core.Models;

/// <summary>Monster / NPC combat AI modes (admin-tunable).</summary>
public static class NpcAiBehaviors
{
    /// <summary>Attack nearby players on sight.</summary>
    public const string Aggressive = "Aggressive";

    /// <summary>Flee when damaged or when players approach.</summary>
    public const string Flee = "Flee";

    /// <summary>On aggro, pull nearby friends of the same template into the fight.</summary>
    public const string CallFriend = "CallFriend";

    /// <summary>Default: only fight back after being hit (or when already aggroed).</summary>
    public const string Retaliate = "Retaliate";

    public static readonly string[] All =
    [
        Aggressive,
        Flee,
        CallFriend,
        Retaliate
    ];

    public static string Normalize(string? value) =>
        All.FirstOrDefault(a => string.Equals(a, value, StringComparison.OrdinalIgnoreCase))
        ?? Retaliate;
}

/// <summary>One loot drop line for an NPC template.</summary>
public sealed record NpcLootEntry(
    string ItemDefinitionId,
    int MinQuantity,
    int MaxQuantity,
    float DropChance);

/// <summary>
/// Admin-editable overlay for an NPC template (health, XP, AI, loot, guard radius, eat/sleep).
/// Applied live onto matching <see cref="NpcActor"/> instances.
/// </summary>
public sealed class NpcTemplateTuning
{
    public string TemplateId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = NpcRoles.Villager;
    public float MaxHealth { get; set; } = 40f;
    public float KillXp { get; set; }
    public string AiBehavior { get; set; } = NpcAiBehaviors.Retaliate;
    public float AggroRadius { get; set; } = 3.5f;
    public float FleeHealthRatio { get; set; } = 0.35f;
    public float GuardRadius { get; set; } = 8f;
    public float PatrolRadius { get; set; } = 6f;
    public List<NpcLootEntry> Loot { get; set; } = new();

    /// <summary>Optional meal window (hour-of-day). Null = no dedicated eat duty.</summary>
    public float? EatStartHour { get; set; }
    public float? EatEndHour { get; set; }
    public float? EatWaypointX { get; set; }
    public float? EatWaypointY { get; set; }
    public float? EatWaypointZ { get; set; }

    /// <summary>Optional sleep window. Null = no dedicated sleep duty.</summary>
    public float? SleepStartHour { get; set; }
    public float? SleepEndHour { get; set; }
    public float? SleepWaypointX { get; set; }
    public float? SleepWaypointY { get; set; }
    public float? SleepWaypointZ { get; set; }

    public NpcTemplateTuning Clone() => new()
    {
        TemplateId = TemplateId,
        DisplayName = DisplayName,
        Role = Role,
        MaxHealth = MaxHealth,
        KillXp = KillXp,
        AiBehavior = AiBehavior,
        AggroRadius = AggroRadius,
        FleeHealthRatio = FleeHealthRatio,
        GuardRadius = GuardRadius,
        PatrolRadius = PatrolRadius,
        Loot = Loot.Select(l => l).ToList(),
        EatStartHour = EatStartHour,
        EatEndHour = EatEndHour,
        EatWaypointX = EatWaypointX,
        EatWaypointY = EatWaypointY,
        EatWaypointZ = EatWaypointZ,
        SleepStartHour = SleepStartHour,
        SleepEndHour = SleepEndHour,
        SleepWaypointX = SleepWaypointX,
        SleepWaypointY = SleepWaypointY,
        SleepWaypointZ = SleepWaypointZ
    };
}

/// <summary>Editable shop stock line for admin tooling.</summary>
public sealed class ShopStockTuning
{
    public string ItemDefinitionId { get; set; } = string.Empty;
    public int BuyPriceScales { get; set; }
    public int SellPriceScales { get; set; }
    public int StockQuantity { get; set; }

    public ShopStockTuning Clone() => new()
    {
        ItemDefinitionId = ItemDefinitionId,
        BuyPriceScales = BuyPriceScales,
        SellPriceScales = SellPriceScales,
        StockQuantity = StockQuantity
    };
}

/// <summary>Editable shop definition for admin tooling.</summary>
public sealed class ShopTuning
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<ShopStockTuning> Stock { get; set; } = new();

    public ShopTuning Clone() => new()
    {
        Id = Id,
        Name = Name,
        Stock = Stock.Select(s => s.Clone()).ToList()
    };

    public ShopDefinition ToDefinition() => new(
        Id,
        Name,
        Stock.Select(s => new ShopStockEntry(
            s.ItemDefinitionId,
            s.BuyPriceScales,
            s.SellPriceScales,
            s.StockQuantity)).ToArray());
}

/// <summary>Aggregate admin payload for NPC + shop tooling.</summary>
public sealed record NpcAdminStateDto(
    IReadOnlyList<NpcTemplateTuning> Templates,
    IReadOnlyList<ShopTuning> Shops,
    float GuardAggroThreshold,
    float WorldTimeOfDayHours);

/// <summary>Admin PATCH body for NPC template tuning.</summary>
public sealed class NpcTemplateTuningUpdateRequest
{
    public float? MaxHealth { get; set; }
    public float? KillXp { get; set; }
    public string? AiBehavior { get; set; }
    public float? AggroRadius { get; set; }
    public float? FleeHealthRatio { get; set; }
    public float? GuardRadius { get; set; }
    public float? PatrolRadius { get; set; }
    public List<NpcLootEntry>? Loot { get; set; }
    public float? EatStartHour { get; set; }
    public float? EatEndHour { get; set; }
    public float? EatWaypointX { get; set; }
    public float? EatWaypointY { get; set; }
    public float? EatWaypointZ { get; set; }
    public bool ClearEat { get; set; }
    public float? SleepStartHour { get; set; }
    public float? SleepEndHour { get; set; }
    public float? SleepWaypointX { get; set; }
    public float? SleepWaypointY { get; set; }
    public float? SleepWaypointZ { get; set; }
    public bool ClearSleep { get; set; }
}

/// <summary>Admin PATCH body for a shop stock line (create or update by item id).</summary>
public sealed class ShopStockUpdateRequest
{
    public string ItemDefinitionId { get; set; } = string.Empty;
    public int? BuyPriceScales { get; set; }
    public int? SellPriceScales { get; set; }
    public int? StockQuantity { get; set; }
    public bool Remove { get; set; }
}
