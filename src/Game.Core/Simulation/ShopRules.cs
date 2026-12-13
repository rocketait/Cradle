using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>Buy/sell against shop catalogs using Lowgrade Scales as currency.</summary>
public static class ShopRules
{
    public static IReadOnlyList<ShopOfferSnapshot> BuildOffers(
        ShopDefinition shop,
        Func<string, string> resolveItemName,
        IReadOnlyDictionary<string, int>? liveStock = null)
    {
        var offers = new List<ShopOfferSnapshot>(shop.Stock.Count);
        foreach (var line in shop.Stock)
        {
            var remaining = liveStock is not null && liveStock.TryGetValue(line.ItemDefinitionId, out var qty)
                ? qty
                : line.StockQuantity;
            offers.Add(new ShopOfferSnapshot(
                ItemDefinitionId: line.ItemDefinitionId,
                ItemName: resolveItemName(line.ItemDefinitionId),
                BuyPriceScales: line.BuyPriceScales,
                SellPriceScales: line.SellPriceScales,
                StockRemaining: remaining));
        }

        return offers;
    }

    public static bool TryBuy(
        ShopDefinition shop,
        string itemDefinitionId,
        int quantity,
        IDictionary<string, int> liveStock,
        Func<string, int, bool> trySpend,
        Func<string, int, bool> tryDeposit,
        out string message)
    {
        if (quantity <= 0)
        {
            message = "Quantity must be positive.";
            return false;
        }

        var line = shop.Stock.FirstOrDefault(s =>
            string.Equals(s.ItemDefinitionId, itemDefinitionId, StringComparison.OrdinalIgnoreCase));
        if (line is null)
        {
            message = "That item is not sold here.";
            return false;
        }

        if (!liveStock.TryGetValue(line.ItemDefinitionId, out var stock))
        {
            stock = line.StockQuantity;
            liveStock[line.ItemDefinitionId] = stock;
        }

        if (stock < quantity)
        {
            message = "Not enough stock.";
            return false;
        }

        var cost = line.BuyPriceScales * quantity;
        if (!trySpend(ShopCatalog.CurrencyItemId, cost))
        {
            message = $"Need {cost} Lowgrade Scales.";
            return false;
        }

        if (!tryDeposit(line.ItemDefinitionId, quantity))
        {
            // Refund scales best-effort.
            tryDeposit(ShopCatalog.CurrencyItemId, cost);
            message = "No room for that purchase.";
            return false;
        }

        liveStock[line.ItemDefinitionId] = stock - quantity;
        message = $"Bought {quantity}× {line.ItemDefinitionId} for {cost} scales.";
        return true;
    }

    public static bool TrySell(
        ShopDefinition shop,
        string itemDefinitionId,
        int quantity,
        IDictionary<string, int> liveStock,
        Func<string, int, bool> trySpend,
        Func<string, int, bool> tryDeposit,
        out string message)
    {
        if (quantity <= 0)
        {
            message = "Quantity must be positive.";
            return false;
        }

        var line = shop.Stock.FirstOrDefault(s =>
            string.Equals(s.ItemDefinitionId, itemDefinitionId, StringComparison.OrdinalIgnoreCase));
        if (line is null || line.SellPriceScales <= 0)
        {
            message = "The merchant will not buy that.";
            return false;
        }

        if (!trySpend(line.ItemDefinitionId, quantity))
        {
            message = $"You do not have {quantity}× {line.ItemDefinitionId}.";
            return false;
        }

        var payout = line.SellPriceScales * quantity;
        if (!tryDeposit(ShopCatalog.CurrencyItemId, payout))
        {
            tryDeposit(line.ItemDefinitionId, quantity);
            message = "No room for the scales payout.";
            return false;
        }

        if (!liveStock.TryGetValue(line.ItemDefinitionId, out var stock))
        {
            stock = line.StockQuantity;
        }

        liveStock[line.ItemDefinitionId] = stock + quantity;
        message = $"Sold {quantity}× {line.ItemDefinitionId} for {payout} scales.";
        return true;
    }
}
