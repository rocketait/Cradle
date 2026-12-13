using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>Valley shop stock catalogs priced in Lowgrade Scales.</summary>
public static class ShopCatalog
{
    public const string ValleyStallId = "valley-stall";
    public const string CurrencyItemId = "lowgrade-scale";

    private static readonly ShopDefinition[] All =
    [
        new ShopDefinition(
            Id: ValleyStallId,
            Name: "Wei's Valley Stall",
            Stock:
            [
                new ShopStockEntry("orus-fruit", BuyPriceScales: 3, SellPriceScales: 1, StockQuantity: 20),
                new ShopStockEntry("healing-salve", BuyPriceScales: 6, SellPriceScales: 2, StockQuantity: 12),
                new ShopStockEntry("spirit-water-flask", BuyPriceScales: 5, SellPriceScales: 2, StockQuantity: 10),
                new ShopStockEntry(ResourceDropRules.PlantFiberId, BuyPriceScales: 2, SellPriceScales: 1, StockQuantity: 40),
                new ShopStockEntry(ResourceDropRules.CutWoodId, BuyPriceScales: 2, SellPriceScales: 1, StockQuantity: 30)
            ])
    ];

    public static ShopDefinition? Get(string shopId) =>
        All.FirstOrDefault(s => string.Equals(s.Id, shopId, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<ShopDefinition> AllShops => All;
}
