namespace Game.Core.Spatial;

/// <summary>
/// Discrete spatial chunk coordinate subdividing continuous world (X, Y) coordinates.
/// </summary>
public readonly record struct ChunkCoord(int X, int Y)
{
    public const float ChunkSize = 16f;

    public static ChunkCoord FromPosition(float x, float y) =>
        new((int)MathF.Floor(x / ChunkSize), (int)MathF.Floor(y / ChunkSize));

    public bool IsWithinNeighborhood(ChunkCoord other, int radius = 1) =>
        Math.Abs(X - other.X) <= radius && Math.Abs(Y - other.Y) <= radius;
}
