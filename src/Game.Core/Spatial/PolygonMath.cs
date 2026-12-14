namespace Game.Core.Spatial;

/// <summary>Lightweight 2D polygon helpers for zone ownership (local or global XY).</summary>
public static class PolygonMath
{
    /// <summary>
    /// Ray-cast point-in-polygon. Vertices are ordered (CW or CCW). Degenerate (&lt;3) → false.
    /// Boundary points count as inside (inclusive edges).
    /// </summary>
    public static bool Contains(IReadOnlyList<(float X, float Y)>? polygon, float x, float y)
    {
        if (polygon is null || polygon.Count < 3)
        {
            return false;
        }

        // Inclusive boundary: treat near-edge as inside so shared seams stay walkable.
        if (IsOnBoundary(polygon, x, y))
        {
            return true;
        }

        var inside = false;
        for (var i = 0; i < polygon.Count; i++)
        {
            var (x1, y1) = polygon[i];
            var (x2, y2) = polygon[(i + 1) % polygon.Count];
            var intersect =
                ((y1 > y) != (y2 > y)) &&
                (x < (x2 - x1) * (y - y1) / (y2 - y1 + 0f) + x1);
            if (intersect)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    public static (float MinX, float MinY, float MaxX, float MaxY) Bounds(
        IReadOnlyList<(float X, float Y)> polygon)
    {
        var minX = float.PositiveInfinity;
        var minY = float.PositiveInfinity;
        var maxX = float.NegativeInfinity;
        var maxY = float.NegativeInfinity;
        foreach (var (x, y) in polygon)
        {
            minX = MathF.Min(minX, x);
            minY = MathF.Min(minY, y);
            maxX = MathF.Max(maxX, x);
            maxY = MathF.Max(maxY, y);
        }

        return (minX, minY, maxX, maxY);
    }

    public static bool IsOnBoundary(
        IReadOnlyList<(float X, float Y)> polygon,
        float x,
        float y,
        float eps = 0.02f)
    {
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            if (PointSegmentDistance(x, y, a.X, a.Y, b.X, b.Y) <= eps)
            {
                return true;
            }
        }

        return false;
    }

    public static float PointSegmentDistance(
        float px,
        float py,
        float ax,
        float ay,
        float bx,
        float by)
    {
        var abx = bx - ax;
        var aby = by - ay;
        var lenSq = abx * abx + aby * aby;
        if (lenSq < 1e-12f)
        {
            var dx = px - ax;
            var dy = py - ay;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        var t = Math.Clamp(((px - ax) * abx + (py - ay) * aby) / lenSq, 0f, 1f);
        var qx = ax + t * abx;
        var qy = ay + t * aby;
        var ex = px - qx;
        var ey = py - qy;
        return MathF.Sqrt(ex * ex + ey * ey);
    }

    /// <summary>Sample points along each edge at ~1 unit spacing (inclusive endpoints once).</summary>
    public static List<(float X, float Y)> SamplePerimeter(
        IReadOnlyList<(float X, float Y)> polygon,
        float spacing = 1f)
    {
        var list = new List<(float X, float Y)>();
        if (polygon.Count < 2)
        {
            return list;
        }

        var seen = new HashSet<(int, int)>();
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var len = MathF.Sqrt(dx * dx + dy * dy);
            var steps = Math.Max(1, (int)MathF.Ceiling(len / MathF.Max(spacing, 0.25f)));
            for (var s = 0; s <= steps; s++)
            {
                var t = s / (float)steps;
                var x = a.X + dx * t;
                var y = a.Y + dy * t;
                var key = ((int)MathF.Round(x), (int)MathF.Round(y));
                if (seen.Add(key))
                {
                    list.Add((x, y));
                }
            }
        }

        return list;
    }
}
