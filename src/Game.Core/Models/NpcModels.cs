using Game.Core.Spatial;

namespace Game.Core.Models;

/// <summary>Stable role tags for valley NPCs.</summary>
public static class NpcRoles
{
    public const string Villager = "Villager";
    public const string Farmer = "Farmer";
    public const string Crafter = "Crafter";
    public const string Guard = "Guard";
    public const string Merchant = "Merchant";
    public const string Vermin = "Vermin";
    /// <summary>Teaches hidden craft recipes (discovery, not wiki dump).</summary>
    public const string CrafterTeacher = "CrafterTeacher";
    /// <summary>Teaches Path affiliation, techniques, and cycling methods.</summary>
    public const string SacredArtsTeacher = "SacredArtsTeacher";
    /// <summary>Sacred beast — hostile wildlife; some templates can be tamed into companions.</summary>
    public const string SacredBeast = "SacredBeast";
}

/// <summary>Duty kinds resolved from schedule hour-of-day.</summary>
public static class NpcDutyKinds
{
    public const string Idle = "Idle";
    public const string Farm = "Farm";
    public const string Craft = "Craft";
    public const string Patrol = "Patrol";
    public const string GuardPost = "GuardPost";
    public const string Shop = "Shop";
    public const string Eat = "Eat";
    public const string Sleep = "Sleep";
    /// <summary>Daytime teaching post (crafter bench or training yard).</summary>
    public const string Teach = "Teach";
}

/// <summary>Kinds of knowledge an NPC can teach via Talk → Learn.</summary>
public static class NpcTeachKinds
{
    public const string Recipe = "Recipe";
    public const string Technique = "Technique";
    public const string Cycling = "Cycling";
    public const string ClanPath = "ClanPath";
    public const string SchoolPath = "SchoolPath";
}

/// <summary>Quest taxonomy. Invisible quests stay out of UI until discovered or completed.</summary>
public static class QuestKinds
{
    public const string Kill = "Kill";
    public const string Deliver = "Deliver";
    public const string Invisible = "Invisible";
    /// <summary>Family First Boil — progress tracks peak <c>CoreDensity</c> while Focusing.</summary>
    public const string Focus = "Focus";
}

/// <summary>Per-character quest progress statuses persisted in <c>QuestProgressJson</c>.</summary>
public static class QuestStatuses
{
    public const string Hidden = "Hidden";
    public const string Available = "Available";
    public const string Active = "Active";
    public const string Completed = "Completed";
}

/// <summary>One scheduled duty window for an NPC (hours wrap across midnight).</summary>
public sealed record NpcScheduleEntry(
    float StartHourInclusive,
    float EndHourExclusive,
    string DutyKind,
    float WaypointX,
    float WaypointY,
    float WaypointZ = 0f);

/// <summary>Authoring seed for a valley NPC (catalog → runtime <see cref="NpcActor"/>).</summary>
public sealed record NpcDefinition(
    Guid Id,
    string TemplateId,
    string Name,
    string Role,
    string ZoneId,
    float HomeX,
    float HomeY,
    float HomeZ,
    float MaxHealth,
    bool IsHostile,
    bool CanTalk,
    bool OffersShop,
    string? ShopId,
    IReadOnlyList<string> OfferedQuestIds,
    IReadOnlyList<NpcScheduleEntry> Schedule,
    string Greeting,
    string IconGlyph = "☺",
    string ColorHex = "#fbbf24",
    IReadOnlyList<string>? TeachRecipeIds = null,
    IReadOnlyList<string>? TeachTechniqueIds = null,
    IReadOnlyList<string>? TeachCyclingIds = null,
    string? TeachClanId = null,
    string? TeachSchoolId = null,
    /// <summary>Lowgrade Scales fee for technique/cycling Learn offers (0 = quest/unlock only).</summary>
    int TeachFeeScales = 0);

/// <summary>Live in-memory NPC simulated inside <c>TickEngine</c>.</summary>
public sealed class NpcActor
{
    public Guid Id { get; init; }
    public string TemplateId { get; init; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Role { get; set; } = NpcRoles.Villager;
    public string ZoneId { get; set; } = "StartingValley_Center";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float HomeX { get; set; }
    public float HomeY { get; set; }
    public float HomeZ { get; set; }
    public float FacingX { get; set; }
    public float FacingY { get; set; } = 1f;
    public float Health { get; set; } = 40f;
    public float MaxHealth { get; set; } = 40f;
    public bool IsHostile { get; set; }
    public bool CanTalk { get; set; } = true;
    public bool OffersShop { get; set; }
    public string? ShopId { get; set; }
    public IReadOnlyList<string> OfferedQuestIds { get; set; } = Array.Empty<string>();
    public IReadOnlyList<NpcScheduleEntry> Schedule { get; set; } = Array.Empty<NpcScheduleEntry>();
    public string Greeting { get; set; } = string.Empty;
    public string IconGlyph { get; set; } = "☺";
    public string ColorHex { get; set; } = "#fbbf24";
    public string CurrentDuty { get; set; } = NpcDutyKinds.Idle;
    public float TargetX { get; set; }
    public float TargetY { get; set; }
    public float TargetZ { get; set; }
    public Guid? AggroCharacterId { get; set; }
    public float AttackCooldownRemaining { get; set; }
    public float RespawnSecondsRemaining { get; set; }
    public string AiBehavior { get; set; } = NpcAiBehaviors.Retaliate;
    public float AggroRadius { get; set; } = 3.5f;
    public float FleeHealthRatio { get; set; } = 0.35f;
    public float GuardRadius { get; set; } = 8f;
    public float PatrolRadius { get; set; } = 6f;
    /// <summary>
    /// Large creatures may aggro/attack across floors; small beasts (fox, hare, rat) need same-floor Z.
    /// </summary>
    public bool IsLarge { get; set; }
    public float KillXp { get; set; }
    public IReadOnlyList<NpcLootEntry> Loot { get; set; } = Array.Empty<NpcLootEntry>();
    public IReadOnlyList<string> TeachRecipeIds { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> TeachTechniqueIds { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> TeachCyclingIds { get; set; } = Array.Empty<string>();
    public string? TeachClanId { get; set; }
    public string? TeachSchoolId { get; set; }
    public int TeachFeeScales { get; set; }
    public ChunkCoord Chunk => ChunkCoord.FromPosition(X, Y);

    public WorldNpcSnapshot ToSnapshot() => new(
        NpcId: Id,
        TemplateId: TemplateId,
        Name: Name,
        Role: Role,
        ZoneId: ZoneId,
        X: MathF.Round(X, 2),
        Y: MathF.Round(Y, 2),
        Z: MathF.Round(Z, 2),
        FacingX: MathF.Round(FacingX, 2),
        FacingY: MathF.Round(FacingY, 2),
        ChunkX: Chunk.X,
        ChunkY: Chunk.Y,
        Health: MathF.Round(Health, 1),
        MaxHealth: MathF.Round(MaxHealth, 1),
        CurrentDuty: CurrentDuty,
        IsHostile: IsHostile,
        CanTalk: CanTalk && RespawnSecondsRemaining <= 0f,
        OffersShop: OffersShop,
        IconGlyph: IconGlyph,
        ColorHex: ColorHex,
        IsAlive: RespawnSecondsRemaining <= 0f && Health > 0.05f);
}

/// <summary>Authoritative NPC entity included in world snapshots.</summary>
public sealed record WorldNpcSnapshot(
    Guid NpcId,
    string TemplateId,
    string Name,
    string Role,
    string ZoneId,
    float X,
    float Y,
    float Z,
    float FacingX,
    float FacingY,
    int ChunkX,
    int ChunkY,
    float Health,
    float MaxHealth,
    string CurrentDuty,
    bool IsHostile,
    bool CanTalk,
    bool OffersShop,
    string IconGlyph,
    string ColorHex,
    bool IsAlive);

/// <summary>
/// Compact pose/vitals patch for an NPC the client already has from a prior full <see cref="WorldNpcSnapshot"/>.
/// Used on hot packets so a single walker does not re-ship the whole neighborhood catalog (~5KB).
/// </summary>
public sealed record WorldNpcMotionSnapshot(
    Guid NpcId,
    float X,
    float Y,
    float Z,
    float FacingX,
    float FacingY,
    int ChunkX,
    int ChunkY,
    float Health,
    string CurrentDuty,
    bool IsHostile,
    bool CanTalk,
    bool IsAlive);

/// <summary>One authored quest definition (catalog).</summary>
public sealed record QuestDefinition(
    string Id,
    string Title,
    string Description,
    string Kind,
    string? GiverNpcTemplateId,
    string? TargetTemplateId,
    string? DeliverItemDefinitionId,
    int RequiredCount,
    string? RewardItemDefinitionId,
    int RewardQuantity,
    int RewardScales,
    bool IsInvisible,
    string CompletionMessage,
    string? RewardReputationFactionId = null,
    int RewardReputationAmount = 0,
    IReadOnlyList<string>? RewardTechniqueIds = null,
    IReadOnlyList<string>? RewardCyclingIds = null,
    string? RewardUnlockTeachId = null,
    string? UnlocksFactionJoinId = null,
    /// <summary>Offer only after this quest id is Completed (starter boil → path lines).</summary>
    string? RequiresCompletedQuestId = null,
    /// <summary>Offer when any listed quest is Completed (e.g. Light or Dreams path before Fox Favor).</summary>
    IReadOnlyList<string>? RequiresAnyCompletedQuestIds = null,
    /// <summary>
    /// Soft path gate: when set, offer if the active core's dominant aspect matches,
    /// or while still Pure if <see cref="AllowWhilePure"/> is true.
    /// </summary>
    string? RequiresAspect = null,
    /// <summary>When true, Pure cores still see this aspect-gated quest (pick a line early).</summary>
    bool AllowWhilePure = false);

/// <summary>Persisted per-character quest row inside <c>QuestProgressJson</c>.</summary>
public sealed class PlayerQuestProgress
{
    public string QuestId { get; set; } = string.Empty;
    public string Status { get; set; } = QuestStatuses.Hidden;
    public int Progress { get; set; }
    public bool Discovered { get; set; }
}

/// <summary>Client-safe quest row (invisible quests omitted until discovered/completed).</summary>
public sealed record QuestLogEntrySnapshot(
    string QuestId,
    string Title,
    string Description,
    string Kind,
    string Status,
    int Progress,
    int RequiredCount,
    string? GiverName);

/// <summary>One shop stock line.</summary>
public sealed record ShopStockEntry(
    string ItemDefinitionId,
    int BuyPriceScales,
    int SellPriceScales,
    int StockQuantity);

/// <summary>Shop catalog seed.</summary>
public sealed record ShopDefinition(
    string Id,
    string Name,
    IReadOnlyList<ShopStockEntry> Stock);

/// <summary>Client shop offer row.</summary>
public sealed record ShopOfferSnapshot(
    string ItemDefinitionId,
    string ItemName,
    int BuyPriceScales,
    int SellPriceScales,
    int StockRemaining);

/// <summary>Dialogue / interact payload returned by TalkToNpc.</summary>
/// <summary>One teachable offer shown in Talk UI (anti-wiki: only what this NPC will share).</summary>
public sealed record NpcTeachOfferSnapshot(
    string Kind,
    string Id,
    string Label,
    string Summary,
    bool AlreadyKnown,
    int FeeScales = 0,
    string? LockedReason = null);

public sealed record NpcInteractResult(
    bool Success,
    string Message,
    Guid? NpcId = null,
    string? NpcName = null,
    string? Role = null,
    bool OffersShop = false,
    string? ShopId = null,
    IReadOnlyList<QuestLogEntrySnapshot>? AvailableQuests = null,
    IReadOnlyList<QuestLogEntrySnapshot>? ActiveQuests = null,
    IReadOnlyList<ShopOfferSnapshot>? ShopOffers = null,
    IReadOnlyList<QuestLogEntrySnapshot>? QuestLog = null,
    IReadOnlyList<NpcTeachOfferSnapshot>? TeachOffers = null);

/// <summary>Citizen home AABB guarded by valley guards.</summary>
public sealed record GuardHomeZone(
    string ZoneId,
    float MinX,
    float MaxX,
    float MinY,
    float MaxY,
    float MinZ,
    float MaxZ);
