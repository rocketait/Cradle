using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Aura trees / sacred aura trees — living flora that radiate Vital Aura (Cradle lore).
/// Distinct from mundane <see cref="WorldTileTypes.Tree"/> timber stands.
/// </summary>
public static class SacredFloraCatalog
{
    public const string AuraSourceKind = "AuraFlora";

    public readonly record struct AuraFloraEmission(
        string Aspect,
        float PeakDensity,
        float PeakAmount,
        float Radius,
        float RegenPerSecond);

    public static AuraFloraEmission? EmissionFor(string? tileType) =>
        WorldTileTypes.Normalize(tileType) switch
        {
            WorldTileTypes.AuraTree => new(
                AuraAspects.Life,
                PeakDensity: 0.78f,
                PeakAmount: 920f,
                Radius: 4.2f,
                RegenPerSecond: 0.95f),
            WorldTileTypes.SacredAuraTree => new(
                AuraAspects.Life,
                PeakDensity: 1.18f,
                PeakAmount: 1650f,
                Radius: 5.8f,
                RegenPerSecond: 1.45f),
            _ => null
        };

    public static WorldAuraSource BuildSourceForTile(WorldTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var emission = EmissionFor(tile.TileType)
                       ?? throw new ArgumentException($"Tile {tile.TileType} is not aura flora.", nameof(tile));

        var terrainZ = 0f; // relative Z resolved by caller when known; store absolute tile Z for now
        return new WorldAuraSource
        {
            Id = tile.Id,
            ZoneId = tile.ZoneId,
            Name = string.Equals(tile.TileType, WorldTileTypes.SacredAuraTree, StringComparison.OrdinalIgnoreCase)
                ? "Sacred Aura Tree"
                : "Aura Tree",
            SourceKind = AuraSourceKind,
            X = tile.TileX + 0.5f,
            Y = tile.TileY + 0.5f,
            Z = tile.Z - terrainZ,
            Aspect = emission.Aspect,
            PeakDensity = emission.PeakDensity,
            PeakAmount = emission.PeakAmount,
            Radius = emission.Radius,
            RegenPerSecond = emission.RegenPerSecond,
            IsActive = true,
            UpdatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Extra starter placements for grain + aura flora (seeded via <c>StarterSacredFloraSeeded</c>).
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildStarterSacredFlora(string zoneId = "StartingValley_Center")
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;

        void Add(int x, int y, string type)
        {
            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            var groundZ = Spatial.TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
            var placeZ = WorldTileTypes.SnapZ(
                WorldTileTypes.ResolveGroundedPropZ(type, 0f, groundZ));
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = placeZ,
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
        }

        // Grain patches near the meadow (away from thornvine).
        Add(4, 12, WorldTileTypes.GrainCrop);
        Add(5, 13, WorldTileTypes.GrainCrop);
        Add(-3, 12, WorldTileTypes.GrainCrop);

        // Aura trees near the Ancient Spirit Grove landmark (−2, −16).
        Add(-1, -14, WorldTileTypes.AuraTree);
        Add(-4, -15, WorldTileTypes.AuraTree);
        Add(0, -17, WorldTileTypes.SacredAuraTree);

        return list;
    }
}
