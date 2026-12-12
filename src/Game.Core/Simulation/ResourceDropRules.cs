using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Deterministic salvage from broken structures and natural props, and which materials mend them.
/// </summary>
public static class ResourceDropRules
{
    public const string CutWoodId = "cut-wood";
    public const string RoughStoneId = "rough-stone";
    public const string PlantFiberId = "plant-fiber";

    /// <summary>Health restored to a damaged structure by one matching material.</summary>
    public const float RepairHealthPerItem = 90f;

    /// <summary>Default wind-up when repairing (overridden by the equipped hammer's CastSeconds).</summary>
    public const float DefaultRepairCastSeconds = 2.2f;

    public const string IronHammerId = "iron-hammer";

    public readonly record struct ResourceDrop(string ItemId, int Quantity);

    public static bool IsRepairMaterial(string? itemId) =>
        string.Equals(itemId, CutWoodId, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(itemId, RoughStoneId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Material that mends this structure, or null for natural props and anything that is not built.
    /// </summary>
    public static string? MaterialForStructure(string? tileType)
    {
        var type = WorldTileTypes.Normalize(tileType);
        return type switch
        {
            WorldTileTypes.StoneWall or WorldTileTypes.StoneFloor => RoughStoneId,
            WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or WorldTileTypes.Railing or
            WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest => CutWoodId,
            _ => null
        };
    }

    public static bool CanRepair(string? tileType, string? itemId) =>
        MaterialForStructure(tileType) is string needed &&
        string.Equals(needed, itemId, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<ResourceDrop> GetDrops(string? tileType, int tileX, int tileY)
    {
        var type = WorldTileTypes.Normalize(tileType);
        var roll = Math.Abs(unchecked(tileX * 17 + tileY * 31)) % 3;
        return type switch
        {
            WorldTileTypes.Tree => [new ResourceDrop(CutWoodId, 2 + roll)],
            WorldTileTypes.Rock => [new ResourceDrop(RoughStoneId, 2 + (roll % 2))],
            WorldTileTypes.Boulder => [new ResourceDrop(RoughStoneId, 4 + roll)],
            WorldTileTypes.Bush => [new ResourceDrop(PlantFiberId, 1 + roll)],
            WorldTileTypes.StoneWall => [new ResourceDrop(RoughStoneId, 2)],
            WorldTileTypes.StoneFloor => [new ResourceDrop(RoughStoneId, 1)],
            WorldTileTypes.WoodWall => [new ResourceDrop(CutWoodId, 2)],
            WorldTileTypes.WoodFloor or WorldTileTypes.Railing => [new ResourceDrop(CutWoodId, 1)],
            WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest => [new ResourceDrop(CutWoodId, 1)],
            _ => []
        };
    }
}
