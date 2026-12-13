namespace Game.Core.Models;

/// <summary>
/// Physical size tier of an item used to determine which storage containers can hold it.
/// </summary>
public static class ItemSizeCategories
{
    public const string Tiny = "Tiny";       // Bulk 1   — Pockets, Backpack, Soulspace, Hands, Chest, Cart, PackAnimal
    public const string Small = "Small";     // Bulk 2   — Pockets, Backpack, Soulspace, Hands, Chest, Cart, PackAnimal
    public const string Medium = "Medium";   // Bulk 4-10 — Backpack, Soulspace, Hands, Chest, Cart, PackAnimal (too big for Pockets!)
    public const string Large = "Large";     // Bulk 11-20 — Hands, Chest, Cart, PackAnimal (too big for Pockets & Backpack!)
    public const string Huge = "Huge";       // Bulk 21-30 — Hands (2-hand carry), Chest, Cart (too massive for Backpack/PackAnimal!)
}

/// <summary>
/// Storage container archetypes, each with distinct capacity, max item bulk, weight limit,
/// availability rules, and privacy/theft protection.
/// </summary>
public static class ContainerTypes
{
    public const string Hands = "Hands";
    public const string Pockets = "Pockets";
    public const string Backpack = "Backpack";
    public const string Soulspace = "Soulspace";
    public const string Equipment = "Equipment";
    public const string WorldChest = "WorldChest";
    public const string Cart = "Cart";
    public const string PackAnimal = "PackAnimal";
    public const string GroundItem = "GroundItem";
    public const string Workbench = "Workbench";
    public const string Sawmill = "Sawmill";
    public const string Forge = "Forge";

    public static readonly IReadOnlyList<string> PersonalTypes =
    [
        Hands,
        Pockets,
        Backpack,
        Soulspace,
        Equipment
    ];

    /// <summary>Personal storage an unequipped item can return to, in preference order.</summary>
    public static readonly IReadOnlyList<string> UnequipDestinationOrder =
    [
        Backpack,
        Hands,
        Pockets,
        Soulspace
    ];

    public static readonly IReadOnlyList<string> CraftStationTypes =
    [
        Workbench,
        Sawmill,
        Forge
    ];

    public static bool IsEquipment(string? type) =>
        string.Equals(type, Equipment, StringComparison.OrdinalIgnoreCase);

    public static readonly IReadOnlyList<string> WorldTypes =
    [
        WorldChest,
        Cart,
        PackAnimal,
        GroundItem,
        Workbench,
        Sawmill,
        Forge
    ];

    public static bool IsWorldContainer(string? type) =>
        type is WorldChest or Cart or PackAnimal or GroundItem or Workbench or Sawmill or Forge;

    public static bool IsCraftStation(string? type) =>
        type is Workbench or Sawmill or Forge;

    public static bool IsGroundItem(string? type) =>
        string.Equals(type, GroundItem, StringComparison.OrdinalIgnoreCase);

    public static bool IsMobileWorldContainer(string? type) =>
        type is Cart or PackAnimal;

    public static (string DefaultName, int MaxSlots, float MaxWeight, int MaxItemBulk, bool IsStealable, bool IsPrivate) GetDefaults(string containerType) =>
        containerType switch
        {
            Hands => ("Hands (Carrying)", 2, 85f, 30, true, false),
            Pockets => ("Pockets", 12, 8f, 2, true, false),
            Backpack => ("Backpack", 16, 35f, 10, true, false),
            Soulspace => ("Soulspace", 4, 25f, 12, false, true),
            Equipment => ("Equipped Gear", EquipSlots.All.Count, 60f, 10, false, false),
            WorldChest => ("Storage Chest", 24, 350f, 30, true, false),
            Cart => ("Hand Cart", 20, 450f, 30, true, false),
            PackAnimal => ("Pack Mule", 14, 180f, 20, true, false),
            GroundItem => ("Placed Item", 1, 500f, 30, true, false),
            // Craft stations: tiny storage so they show as world props without becoming free chests.
            Workbench => ("Carpenter's Workbench", 4, 40f, 10, false, false),
            Sawmill => ("Valley Sawmill", 4, 40f, 10, false, false),
            Forge => ("Valley Forge", 4, 60f, 12, false, false),
            _ => ("Container", 12, 30f, 10, true, false)
        };
}

/// <summary>
/// Paper Doll equipment slots. Each slot holds at most one item whose
/// <see cref="ItemDefinition.EquipSlot"/> matches.
/// </summary>
public static class EquipSlots
{
    public const string Head = "Head";
    public const string Amulet = "Amulet";
    public const string Weapon = "Weapon";
    public const string Robe = "Robe";
    public const string Ring = "Ring";
    public const string Boots = "Boots";
    /// <summary>Hidden body slot — quest-unlock prosthetic arm (soulsmith).</summary>
    public const string ProstheticArm = "ProstheticArm";
    /// <summary>Hidden body slot — quest-unlock prosthetic eye (soulsmith).</summary>
    public const string ProstheticEye = "ProstheticEye";

    public static readonly IReadOnlyList<string> All =
        [Head, Amulet, Weapon, Robe, Ring, Boots, ProstheticArm, ProstheticEye];

    /// <summary>Slots shown on the default paper-doll strip (prosthetics stay hidden until unlocked).</summary>
    public static readonly IReadOnlyList<string> VisibleDefault =
        [Head, Amulet, Weapon, Robe, Ring, Boots];

    public static bool IsValid(string? slot) =>
        !string.IsNullOrWhiteSpace(slot) &&
        All.Any(s => string.Equals(s, slot.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string? Normalize(string? slot) =>
        string.IsNullOrWhiteSpace(slot)
            ? null
            : All.FirstOrDefault(s => string.Equals(s, slot.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// SQL-backed item catalog definition (<c>dbo.ItemDefinitions</c>). Zero hardcoded runtime world loot —
/// starter items are seeded once into SQL and can be freely tuned or expanded in SQL.
/// </summary>
public sealed class ItemDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Category { get; set; } = "Material";

    public string SizeCategory { get; set; } = ItemSizeCategories.Small;

    /// <summary>
    /// Physical bulk rating checked against a container's <see cref="InventoryContainer.MaxItemBulk"/>.
    /// Pockets accept &lt;= 2, Backpack &lt;= 10, Soulspace &lt;= 12, PackAnimal &lt;= 20, Hands/Cart/Chest &lt;= 30.
    /// </summary>
    public int Bulk { get; set; } = 1;

    public float Weight { get; set; } = 0.5f;

    public int MaxStack { get; set; } = 1;

    public float HealHealth { get; set; }

    public float RestoreMadra { get; set; }

    /// <summary>Optional Vital Aura aspect radiated when placed in the world (ready for dynamic aura items).</summary>
    public string? EmittedAuraAspect { get; set; }

    public float EmittedAuraStrength { get; set; }

    public string IconGlyph { get; set; } = "◆";

    public string ColorHex { get; set; } = "#94a3b8";

    /// <summary>
    /// JSON array of <see cref="ItemActionSpec"/> for weapons/tools (Attack, Dig, Flatten, Raise, Mine).
    /// Empty or null means the item has no interactive actions beyond consumable Use.
    /// </summary>
    public string? ActionsJson { get; set; }

    /// <summary>
    /// Paper Doll slot this item equips into (<see cref="EquipSlots"/>), or null if it cannot be equipped.
    /// Item actions are only usable while the item is equipped.
    /// </summary>
    public string? EquipSlot { get; set; }

    public ItemDefinition Clone() => new()
    {
        Id = Id,
        Name = Name,
        Description = Description,
        Category = Category,
        SizeCategory = SizeCategory,
        Bulk = Bulk,
        Weight = Weight,
        MaxStack = MaxStack,
        HealHealth = HealHealth,
        RestoreMadra = RestoreMadra,
        EmittedAuraAspect = EmittedAuraAspect,
        EmittedAuraStrength = EmittedAuraStrength,
        IconGlyph = IconGlyph,
        ColorHex = ColorHex,
        ActionsJson = ActionsJson,
        EquipSlot = EquipSlot
    };
}

/// <summary>
/// Persistent storage container (<c>dbo.InventoryContainers</c>) belonging either to a character
/// (Hands, Pockets, Backpack, Soulspace) or placed in the 3D world (Chest, Cart, Pack Animal).
/// </summary>
public sealed class InventoryContainer
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? OwnerCharacterId { get; set; }

    public string ContainerType { get; set; } = ContainerTypes.Backpack;

    public string Name { get; set; } = "Backpack";

    public int MaxSlots { get; set; } = 16;

    public float MaxWeight { get; set; } = 35f;

    public int MaxItemBulk { get; set; } = 10;

    public bool IsStealable { get; set; } = true;

    /// <summary>
    /// True for Soulspace: never visible to other players, never inspectable, never stealable.
    /// </summary>
    public bool IsPrivate { get; set; }

    /// <summary>
    /// For wearable containers like Backpack: false when set down / unequipped (making it temporarily unavailable).
    /// </summary>
    public bool IsEquipped { get; set; } = true;

    /// <summary>
    /// For mobile world containers (Cart, PackAnimal): true when hitched/following its owner.
    /// </summary>
    public bool IsFollowing { get; set; }

    /// <summary>
    /// Optional mobility profile key (Cart, PackMule, PhantomHands, ClimbingRam).
    /// Null falls back to defaults for <see cref="ContainerType"/> (Cart vs Pack Mule).
    /// </summary>
    public string? HaulerProfile { get; set; }

    /// <summary>
    /// When set, the container despawns at this UTC time (Phantom Hands, timed summons).
    /// Contents dump to a ground pile on expire.
    /// </summary>
    public DateTime? ExpiresAtUtc { get; set; }

    public string? ZoneId { get; set; }

    public float X { get; set; }

    public float Y { get; set; }

    public float Z { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<InventoryItem> Items { get; set; } = new();

    public InventoryContainer Clone() => new()
    {
        Id = Id,
        OwnerCharacterId = OwnerCharacterId,
        ContainerType = ContainerType,
        Name = Name,
        MaxSlots = MaxSlots,
        MaxWeight = MaxWeight,
        MaxItemBulk = MaxItemBulk,
        IsStealable = IsStealable,
        IsPrivate = IsPrivate,
        IsEquipped = IsEquipped,
        IsFollowing = IsFollowing,
        HaulerProfile = HaulerProfile,
        ExpiresAtUtc = ExpiresAtUtc,
        ZoneId = ZoneId,
        X = X,
        Y = Y,
        Z = Z,
        UpdatedAt = UpdatedAt,
        Items = Items.Select(i => i.Clone()).ToList()
    };
}

/// <summary>
/// Persistent item stack stored inside an <see cref="InventoryContainer"/> (<c>dbo.InventoryItems</c>).
/// </summary>
public sealed class InventoryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ContainerId { get; set; }

    public string ItemDefinitionId { get; set; } = string.Empty;

    public int Quantity { get; set; } = 1;

    public int SlotIndex { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public InventoryItem Clone() => new()
    {
        Id = Id,
        ContainerId = ContainerId,
        ItemDefinitionId = ItemDefinitionId,
        Quantity = Quantity,
        SlotIndex = SlotIndex,
        UpdatedAt = UpdatedAt
    };
}

/// <summary>
/// Lightweight world-canvas snapshot of a visible world container (Chest, Cart, Pack Animal).
/// Private containers like Soulspace are NEVER included here.
/// </summary>
public sealed record WorldContainerSnapshot(
    Guid ContainerId,
    string ContainerType,
    string Name,
    Guid? OwnerCharacterId,
    float X,
    float Y,
    float Z,
    int ItemCount,
    int MaxSlots,
    bool IsFollowing,
    string? ItemDefinitionId = null,
    string? IconGlyph = null,
    string? ColorHex = null,
    int Quantity = 0,
    string? EmittedAuraAspect = null,
    string? HaulerProfile = null);

/// <summary>
/// Detailed container view returned to the owning player's Inventory UI, including real-time
/// availability state and the reason if a container is temporarily locked or out of reach.
/// </summary>
public sealed record InventoryContainerView(
    Guid ContainerId,
    string ContainerType,
    string Name,
    bool IsWorldContainer,
    bool IsAvailable,
    string? UnavailableReason,
    bool IsPrivate,
    bool IsStealable,
    bool IsEquipped,
    bool IsFollowing,
    int UsedSlots,
    int MaxSlots,
    float CurrentWeight,
    float MaxWeight,
    int MaxItemBulk,
    float? Distance,
    IReadOnlyList<InventoryItemView> Items);

public sealed record InventoryItemView(
    Guid ItemId,
    string ItemDefinitionId,
    string Name,
    string Description,
    string Category,
    string SizeCategory,
    int Bulk,
    float UnitWeight,
    float TotalWeight,
    int Quantity,
    int MaxStack,
    int SlotIndex,
    float HealHealth,
    float RestoreMadra,
    string? EmittedAuraAspect,
    string IconGlyph,
    string ColorHex,
    IReadOnlyList<ItemActionView> Actions,
    string? EquipSlot);

public sealed record CharacterInventorySnapshot(
    Guid CharacterId,
    float HandsEncumbranceMultiplier,
    IReadOnlyList<InventoryContainerView> Containers);

public sealed record InventoryActionResult(
    bool Success,
    string Message,
    CharacterInventorySnapshot? Inventory);
