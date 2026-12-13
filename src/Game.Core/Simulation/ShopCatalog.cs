using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>Valley shop stock catalogs priced in Lowgrade Scales.</summary>
public static class ShopCatalog
{
    public const string ValleyStallId = "valley-stall";
    public const string CurrencyItemId = "lowgrade-scale";

    public static IReadOnlyList<ShopTuning> BuildDefaultShops() =>
    [
        new ShopTuning
        {
            Id = ValleyStallId,
            Name = "Wei's Valley Stall",
            Stock =
            [
                new ShopStockTuning
                {
                    ItemDefinitionId = "orus-fruit",
                    BuyPriceScales = 3,
                    SellPriceScales = 1,
                    StockQuantity = 20
                },
                new ShopStockTuning
                {
                    ItemDefinitionId = "healing-salve",
                    BuyPriceScales = 6,
                    SellPriceScales = 2,
                    StockQuantity = 12
                },
                new ShopStockTuning
                {
                    ItemDefinitionId = "spirit-water-flask",
                    BuyPriceScales = 5,
                    SellPriceScales = 2,
                    StockQuantity = 10
                },
                new ShopStockTuning
                {
                    ItemDefinitionId = ResourceDropRules.PlantFiberId,
                    BuyPriceScales = 2,
                    SellPriceScales = 1,
                    StockQuantity = 40
                },
                new ShopStockTuning
                {
                    ItemDefinitionId = ResourceDropRules.CutWoodId,
                    BuyPriceScales = 2,
                    SellPriceScales = 1,
                    StockQuantity = 30
                }
            ]
        }
    ];

    public static ShopDefinition? Get(string shopId) =>
        BuildDefaultShops()
            .FirstOrDefault(s => string.Equals(s.Id, shopId, StringComparison.OrdinalIgnoreCase))
            ?.ToDefinition();

    public static IReadOnlyList<ShopDefinition> AllShops =>
        BuildDefaultShops().Select(s => s.ToDefinition()).ToArray();
}
