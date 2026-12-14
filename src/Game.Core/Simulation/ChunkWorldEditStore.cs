using System.Globalization;

namespace Game.Core.Simulation;

/// <summary>
/// Serializes Phase-4 admin chunk-world edits (placement origin nudges, edge bounds, walkable flags)
/// into <c>dbo.ServerConfigs</c> under the <c>ChunkWorld:</c> prefix.
/// Catalog defaults remain the code seed; SQL overrides win at runtime.
/// </summary>
public static class ChunkWorldEditStore
{
    public const string KeyPrefix = "ChunkWorld:";
    public const string PlacementPrefix = KeyPrefix + "Placement:";
    public const string EdgePrefix = KeyPrefix + "Edge:";

    public static Dictionary<string, string> ToConfigDictionary(
        IEnumerable<ZonePlacement> placements,
        IEnumerable<EdgeLink> edges)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var catalogById = ZonePlacementCatalog.All.ToDictionary(p => p.ZoneId, StringComparer.OrdinalIgnoreCase);
        foreach (var p in placements)
        {
            if (!catalogById.TryGetValue(p.ZoneId, out var catalog))
            {
                continue;
            }

            // Only persist deltas from catalog so fresh DBs stay quiet.
            if (MathF.Abs(p.OriginGX - catalog.OriginGX) > 1e-4f ||
                MathF.Abs(p.OriginGY - catalog.OriginGY) > 1e-4f)
            {
                var prefix = PlacementPrefix + p.ZoneId + ":";
                result[prefix + "OriginGX"] = Format(p.OriginGX);
                result[prefix + "OriginGY"] = Format(p.OriginGY);
            }
        }

        var catalogEdges = ZonePlacementCatalog.AllEdges.ToDictionary(e => e.Label, StringComparer.OrdinalIgnoreCase);
        foreach (var e in edges)
        {
            if (!catalogEdges.TryGetValue(e.Label, out var catalog))
            {
                continue;
            }

            var changed =
                MathF.Abs(e.MinGX - catalog.MinGX) > 1e-4f ||
                MathF.Abs(e.MaxGX - catalog.MaxGX) > 1e-4f ||
                MathF.Abs(e.MinGY - catalog.MinGY) > 1e-4f ||
                MathF.Abs(e.MaxGY - catalog.MaxGY) > 1e-4f ||
                e.IsWalkable != catalog.IsWalkable;
            if (!changed)
            {
                continue;
            }

            var prefix = EdgePrefix + e.Label + ":";
            result[prefix + "MinGX"] = Format(e.MinGX);
            result[prefix + "MaxGX"] = Format(e.MaxGX);
            result[prefix + "MinGY"] = Format(e.MinGY);
            result[prefix + "MaxGY"] = Format(e.MaxGY);
            result[prefix + "Walkable"] = e.IsWalkable ? "true" : "false";
        }

        return result;
    }

    public static void ApplyToLayer(
        ChunkWorldLayer layer,
        IReadOnlyDictionary<string, string>? configs)
    {
        if (configs is null || configs.Count == 0)
        {
            return;
        }

        foreach (var placement in ZonePlacementCatalog.All)
        {
            var prefix = PlacementPrefix + placement.ZoneId + ":";
            var hasX = TryReadFloat(configs, prefix + "OriginGX", out var ox);
            var hasY = TryReadFloat(configs, prefix + "OriginGY", out var oy);
            if (!hasX && !hasY)
            {
                continue;
            }

            layer.SetPlacementOrigin(
                placement.ZoneId,
                hasX ? ox : placement.OriginGX,
                hasY ? oy : placement.OriginGY,
                shiftLinkedEdges: false);
        }

        foreach (var edge in ZonePlacementCatalog.AllEdges)
        {
            var prefix = EdgePrefix + edge.Label + ":";
            var hasMinX = TryReadFloat(configs, prefix + "MinGX", out var minGX);
            var hasMaxX = TryReadFloat(configs, prefix + "MaxGX", out var maxGX);
            var hasMinY = TryReadFloat(configs, prefix + "MinGY", out var minGY);
            var hasMaxY = TryReadFloat(configs, prefix + "MaxGY", out var maxGY);
            var hasWalk = configs.TryGetValue(prefix + "Walkable", out var walkRaw);
            if (!hasMinX && !hasMaxX && !hasMinY && !hasMaxY && !hasWalk)
            {
                continue;
            }

            layer.UpdateEdge(
                edge.Label,
                hasMinX ? minGX : edge.MinGX,
                hasMaxX ? maxGX : edge.MaxGX,
                hasMinY ? minGY : edge.MinGY,
                hasMaxY ? maxGY : edge.MaxGY,
                hasWalk ? ParseBool(walkRaw, edge.IsWalkable) : edge.IsWalkable);
        }
    }

    private static bool TryReadFloat(
        IReadOnlyDictionary<string, string> configs,
        string key,
        out float value)
    {
        value = 0f;
        if (!configs.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
               !float.IsNaN(value) &&
               !float.IsInfinity(value);
    }

    private static bool ParseBool(string? raw, bool fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        if (bool.TryParse(raw, out var b))
        {
            return b;
        }

        if (raw is "1" or "yes" or "Yes" or "YES")
        {
            return true;
        }

        if (raw is "0" or "no" or "No" or "NO")
        {
            return false;
        }

        return fallback;
    }

    private static string Format(float value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);
}
