namespace Game.Core.Models;

/// <summary>
/// Admin-sculpted ground elevation override at integer terrain grid vertex (ZoneId, VertexX, VertexY).
/// Stored in SQL (<c>TerrainVertices</c>) and bilinearly blended with <see cref="Game.Core.Spatial.TerrainHeightmap"/>
/// so admins can raise hills, carve valleys, or flatten building pads without conflicting with <see cref="WorldTile"/> rows.
/// </summary>
public sealed class TerrainVertex
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string ZoneId { get; set; } = "StartingValley_Center";

    public int VertexX { get; set; }

    public int VertexY { get; set; }

    /// <summary>
    /// Sculpted elevation Z in world height units (snapped to 0.25 increments, e.g. -2.0 .. +5.0).
    /// </summary>
    public float Z { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public TerrainVertex Clone() => new()
    {
        Id = Id,
        ZoneId = ZoneId,
        VertexX = VertexX,
        VertexY = VertexY,
        Z = Z,
        UpdatedAt = UpdatedAt
    };
}

/// <summary>
/// Supported admin terrain sculpting operations for the hybrid heightmap.
/// </summary>
public static class TerrainSculptModes
{
    public const string Raise = "Raise";
    public const string Lower = "Lower";
    public const string Flatten = "Flatten";
    public const string Reset = "Reset";

    public static bool IsValid(string? mode) =>
        !string.IsNullOrWhiteSpace(mode) &&
        (string.Equals(mode.Trim(), Raise, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(mode.Trim(), Lower, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(mode.Trim(), Flatten, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(mode.Trim(), Reset, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? mode)
    {
        var trimmed = mode?.Trim();
        if (string.Equals(trimmed, Raise, StringComparison.OrdinalIgnoreCase)) return Raise;
        if (string.Equals(trimmed, Lower, StringComparison.OrdinalIgnoreCase)) return Lower;
        if (string.Equals(trimmed, Flatten, StringComparison.OrdinalIgnoreCase)) return Flatten;
        return Reset;
    }
}
