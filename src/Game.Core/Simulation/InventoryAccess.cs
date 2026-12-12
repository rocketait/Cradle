using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// One item stack located by <see cref="IInventoryAccess.FindStack"/> (bags → hitching hauler → reach piles).
/// </summary>
public readonly record struct InventoryStackHandle(
    Guid ContainerId,
    Guid ItemId,
    string ItemDefinitionId,
    int Quantity);

/// <summary>
/// Result of a high-level inventory spend or deposit.
/// </summary>
public readonly record struct InventoryOpResult(
    bool Success,
    string Message,
    Guid? ContainerId = null)
{
    public static InventoryOpResult Ok(string message, Guid? containerId = null) =>
        new(true, message, containerId);

    public static InventoryOpResult Fail(string message) =>
        new(false, message, null);
}

/// <summary>
/// Generic inventory façade for gameplay systems (repair, dig, build, loot, future crafting).
/// Callers do not need to know personal vs world containers, hitching carts, or ground piles —
/// those rules live behind this API.
/// <para>
/// Obtain under the sim lock via <see cref="TickEngine"/> helpers (see <c>docs/INVENTORY_ACCESS.md</c>).
/// Default reach is <see cref="InventoryRules.WorldContainerReachDistance"/> (3.5).
/// Search / spend order: personal bags → hitching cart/pack → other in-reach storage → ground piles.
/// Deposit order: hitching cart/pack (in reach) → personal bags → new ground pile at the drop point.
/// </para>
/// </summary>
public interface IInventoryAccess
{
    /// <summary>Default horizontal reach for Count / Has / Spend / FindStack.</summary>
    float DefaultReach { get; }

    /// <summary>How many units of <paramref name="itemDefinitionId"/> are available in the search pool.</summary>
    int Count(string itemDefinitionId, float? reach = null);

    /// <summary>True when at least <paramref name="quantity"/> units are available.</summary>
    bool Has(string itemDefinitionId, int quantity = 1, float? reach = null) =>
        Count(itemDefinitionId, reach) >= quantity;

    /// <summary>
    /// Soft-locate one stack (does not spend). Useful before starting a timed cast.
    /// </summary>
    InventoryStackHandle? FindStack(string itemDefinitionId, float? reach = null);

    /// <summary>
    /// Spend materials from the search pool. Fails without partial spend if quantity cannot be met.
    /// </summary>
    InventoryOpResult TrySpend(string itemDefinitionId, int quantity, float? reach = null);

    /// <summary>
    /// Deposit items into hitching hauler / bags, or spawn a ground pile at the drop point.
    /// </summary>
    InventoryOpResult TryDeposit(
        string itemDefinitionId,
        int quantity,
        float dropX,
        float dropY,
        float dropZ);
}
