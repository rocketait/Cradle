using Game.Core.Models;

namespace Game.Core.Spatial;

/// <summary>
/// A single 4x4-unit ambient Vital Aura cell inside a spatial chunk.
/// Only transmitted to clients whose stage rule set allows aura perception (Copper Sight+).
/// </summary>
public sealed record VitalAuraCell(
    float CenterX,
    float CenterY,
    float CellSize,
    string Aspect,
    float Density,
    float Amount,
    string? SecondaryAspect = null,
    float SecondaryRatio = 0f,
    float CenterZ = 0f);

/// <summary>
/// Snapshot of a single Vital Aura cell's aspect(s), concentration (Density), and remaining pool (Amount).
/// </summary>
public readonly record struct AuraSample(
    string Aspect,
    float Density,
    float Amount,
    string? SecondaryAspect = null,
    float SecondaryRatio = 0f);

/// <summary>
/// Result of drawing Vital Aura out of a local cell during cycling.
/// </summary>
public readonly record struct AuraConsumeResult(
    string Aspect,
    float Density,
    float ConsumedAmount,
    float RemainingAmount,
    string? SecondaryAspect = null,
    float SecondaryRatio = 0f);

/// <summary>
/// Summary returned after an Admin spawns a Vital Aura field into the live simulation.
/// </summary>
public sealed record AuraFieldSpawnResult(
    string ZoneId,
    string Aspect,
    float X,
    float Y,
    float Radius,
    float AmountPerCell,
    float Density,
    int CellsInfused,
    string? SecondaryAspect = null,
    float Z = 0f);

/// <summary>
/// Instance-scoped, mutable spatial Vital Aura field per zone and 4x4-unit world cell.
/// Lazily seeds deterministic baseline landmarks/pockets on first access, depletes as Sacred Artists
/// cycle local aura, absorbs released Madra from cast techniques, and supports live Admin field spawns.
/// </summary>
public sealed class VitalAuraField
{
    public const float CellSize = 4f;
    public const int CellsPerChunkAxis = 4; // 4 * 4 = 16 units per chunk
    public const float MinUsableAmount = 0.05f;
    public const float MinVisibleAmount = 1.0f;
    public const float MinVisibleDensity = 0.12f;
    public const float MaxCellAmount = 25000f;
    public const float MaxCellDensity = 5.0f;

    private static readonly (float X, float Y, int CellZ, string Aspect, float PeakDensity, float PeakAmount, float Radius)[] StartingValleyLandmarks =
    [
        // Only elemental/path Vital Aura exists in the world; Pure Madra is generated solely by internal core regeneration.
        // Ground-level (Z = 0) landmarks across Starting Valley:
        (11f, 6f, 0, AuraAspects.Fire, 0.95f, 1800f, 6.5f),
        (-8f, -10f, 0, AuraAspects.Water, 0.92f, 1700f, 6.5f),
        (16f, -10f, 0, AuraAspects.Sword, 0.96f, 1800f, 6.5f),
        (-15f, -2f, 0, AuraAspects.Earth, 0.88f, 1600f, 6.5f),
        (2f, 14f, 0, AuraAspects.Wind, 0.90f, 1650f, 6.5f),
        (-2f, -16f, 0, AuraAspects.Life, 0.92f, 1700f, 6.5f),
        (19f, 15f, 0, AuraAspects.Force, 0.94f, 1750f, 6.5f),

        // Multi-elevation landmarks inside the Sacred Valley Pavilion so each height level has its own distinct Aura!
        (3f, -7f, -1, AuraAspects.Earth, 1.25f, 2200f, 5.5f), // Subterranean Cellar (Z = -1): rich deep Earth aura
        (7f, -5f, 1, AuraAspects.Sword, 1.12f, 2000f, 6.0f),  // 2nd-Floor Pavilion Hall (Z = +1): sharp Sword aura
        (4.5f, -7.5f, 2, AuraAspects.Wind, 1.22f, 2100f, 5.5f) // 3rd-Floor Watchtower (Z = +2): crisp high-altitude Wind aura
    ];

    private readonly Dictionary<AuraCellKey, MutableAuraCell> _cells = new(AuraCellKeyComparer.Instance);

    /// <summary>
    /// Samples the live Vital Aura aspect, density, and remaining amount at 3D world coordinates (x, y, z).
    /// </summary>
    public AuraSample SampleAt(string zoneId, float x, float y, float z = 0f)
    {
        var cell = GetOrSeedCell(zoneId, ToCellCoord(x), ToCellCoord(y), ToCellZ(z));
        return cell.ToSample();
    }

    /// <summary>
    /// Draws up to <paramref name="requestedAmount"/> units of Vital Aura out of the cell at (x, y, z).
    /// Depletes the cell's <c>Amount</c>; once exhausted, the cell clears to empty until replenished.
    /// </summary>
    public AuraConsumeResult ConsumeAt(string zoneId, float x, float y, float requestedAmount, float z = 0f)
    {
        var cell = GetOrSeedCell(zoneId, ToCellCoord(x), ToCellCoord(y), ToCellZ(z));
        if (requestedAmount <= 0f || cell.Amount <= MinUsableAmount || cell.Density < MinVisibleDensity)
        {
            return new AuraConsumeResult(cell.Aspect, 0f, 0f, cell.Amount);
        }

        var drawAspect = cell.Aspect;
        var drawDensity = cell.Density;
        var drawSecondary = cell.SecondaryAspect;
        var drawSecondaryRatio = cell.SecondaryRatio;
        var consumed = MathF.Min(cell.Amount, requestedAmount);
        cell.Amount = MathF.Max(0f, cell.Amount - consumed);

        if (cell.Amount <= MinUsableAmount)
        {
            cell.Amount = 0f;
            cell.Density = 0f;
            cell.SecondaryAspect = null;
            cell.SecondaryRatio = 0f;
        }

        return new AuraConsumeResult(drawAspect, drawDensity, consumed, cell.Amount, drawSecondary, drawSecondaryRatio);
    }

    /// <summary>
    /// Releases dissipated aspected Madra (e.g., from a cast Striker technique) into the local cell as Vital Aura.
    /// Pure Madra dissipates cleanly and never creates Pure Vital Aura in the world.
    /// </summary>
    public AuraSample ReleaseAura(
        string zoneId,
        float x,
        float y,
        string aspect,
        float amount,
        float density,
        float z = 0f)
    {
        if (amount <= 0f || !AuraAspects.IsValidWorldAura(aspect))
        {
            return SampleAt(zoneId, x, y, z);
        }

        var normalizedAspect = AuraAspects.Normalize(aspect);
        var clampedDensity = Math.Clamp(density, 0.15f, MaxCellDensity);
        var cell = GetOrSeedCell(zoneId, ToCellCoord(x), ToCellCoord(y), ToCellZ(z));

        if (cell.Amount <= MinUsableAmount || cell.Density < MinVisibleDensity)
        {
            cell.Aspect = normalizedAspect;
            cell.Amount = MathF.Min(MaxCellAmount, amount);
            cell.Density = clampedDensity;
            cell.SecondaryAspect = null;
            cell.SecondaryRatio = 0f;
            return cell.ToSample();
        }

        if (string.Equals(cell.Aspect, normalizedAspect, StringComparison.OrdinalIgnoreCase))
        {
            var total = cell.Amount + amount;
            cell.Density = Math.Clamp(
                (cell.Density * cell.Amount + clampedDensity * amount) / total,
                0.15f,
                MaxCellDensity);
            cell.Amount = MathF.Min(MaxCellAmount, total);
            return cell.ToSample();
        }

        if (AuraAspects.AreOpposites(cell.Aspect, normalizedAspect))
        {
            // Opposing auras partially cancel each other out.
            if (amount < cell.Amount)
            {
                cell.Amount = MathF.Max(0f, cell.Amount - amount);
                if (cell.Amount <= MinUsableAmount)
                {
                    cell.Amount = 0f;
                    cell.Density = 0f;
                }
            }
            else
            {
                var leftover = amount - cell.Amount;
                if (leftover > MinUsableAmount)
                {
                    cell.Aspect = normalizedAspect;
                    cell.Amount = MathF.Min(MaxCellAmount, leftover);
                    cell.Density = clampedDensity;
                }
                else
                {
                    cell.Amount = 0f;
                    cell.Density = 0f;
                }
            }

            return cell.ToSample();
        }

        // Compatible different aspect: creates or blends a mixed Vital Aura cell.
        if (amount >= cell.Amount)
        {
            var prevAspect = cell.Aspect;
            var prevAmount = cell.Amount;
            var total = MathF.Min(MaxCellAmount, amount + prevAmount);
            cell.Aspect = normalizedAspect;
            cell.SecondaryAspect = prevAspect;
            cell.SecondaryRatio = Math.Clamp(prevAmount / MathF.Max(0.01f, total), 0.10f, 0.49f);
            cell.Density = Math.Clamp(
                (clampedDensity * amount + cell.Density * prevAmount) / MathF.Max(0.01f, total),
                0.15f,
                MaxCellDensity);
            cell.Amount = total;
        }
        else
        {
            var total = MathF.Min(MaxCellAmount, cell.Amount + amount);
            cell.SecondaryAspect = normalizedAspect;
            cell.SecondaryRatio = Math.Clamp(amount / MathF.Max(0.01f, total), 0.10f, 0.49f);
            cell.Density = Math.Clamp(
                (cell.Density * cell.Amount + clampedDensity * amount) / MathF.Max(0.01f, total),
                0.15f,
                MaxCellDensity);
            cell.Amount = total;
        }

        return cell.ToSample();
    }

    /// <summary>
    /// Admin tool: spawns or refills a circular Vital Aura field centered at (centerX, centerY)
    /// with the specified primary aspect, optional secondary aspect (for mixed aura fields),
    /// radius, per-cell amount, and density (gently tapered toward the rim).
    /// </summary>
    public AuraFieldSpawnResult SpawnField(
        string zoneId,
        float centerX,
        float centerY,
        string aspect,
        float radius,
        float amountPerCell,
        float density,
        string? secondaryAspect = null,
        float secondaryRatio = 0.40f,
        float centerZ = 0f)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        if (!AuraAspects.IsValidWorldAura(aspect))
        {
            throw new ArgumentException(
                "Pure Madra does not exist as Vital Aura in the world; choose an elemental/path aspect.",
                nameof(aspect));
        }

        var normalizedAspect = AuraAspects.Normalize(aspect);
        string? normalizedSecondary = null;
        float clampedSecondaryRatio = 0f;

        if (!string.IsNullOrWhiteSpace(secondaryAspect) && AuraAspects.IsValidWorldAura(secondaryAspect))
        {
            var candidate = AuraAspects.Normalize(secondaryAspect);
            if (!string.Equals(candidate, normalizedAspect, StringComparison.OrdinalIgnoreCase) &&
                !AuraAspects.AreOpposites(normalizedAspect, candidate))
            {
                normalizedSecondary = candidate;
                clampedSecondaryRatio = Math.Clamp(secondaryRatio, 0.15f, 0.50f);
            }
        }

        var clampedRadius = Math.Clamp(radius, 2f, 32f);
        var clampedAmount = Math.Clamp(amountPerCell, 5f, MaxCellAmount);
        var clampedDensity = Math.Clamp(density, 0.2f, MaxCellDensity);

        var centerCellX = ToCellCoord(centerX);
        var centerCellY = ToCellCoord(centerY);
        var cellZ = ToCellZ(centerZ);
        var minCellX = ToCellCoord(centerX - clampedRadius);
        var maxCellX = ToCellCoord(centerX + clampedRadius);
        var minCellY = ToCellCoord(centerY - clampedRadius);
        var maxCellY = ToCellCoord(centerY + clampedRadius);

        var cellsInfused = 0;

        for (var cy = minCellY; cy <= maxCellY; cy++)
        {
            for (var cx = minCellX; cx <= maxCellX; cx++)
            {
                var cellCenterX = (cx + 0.5f) * CellSize;
                var cellCenterY = (cy + 0.5f) * CellSize;
                var dx = cellCenterX - centerX;
                var dy = cellCenterY - centerY;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                var isCenterCell = cx == centerCellX && cy == centerCellY;

                if (!isCenterCell && dist > clampedRadius)
                {
                    continue;
                }

                var normalizedDist = Math.Clamp(dist / clampedRadius, 0f, 1f);
                var amountFactor = isCenterCell ? 1f : 1f - 0.45f * normalizedDist;
                var densityFactor = isCenterCell ? 1f : 1f - 0.20f * normalizedDist;

                var cell = GetOrSeedCell(normalizedZone, cx, cy, cellZ);
                cell.Aspect = normalizedAspect;
                cell.SecondaryAspect = normalizedSecondary;
                cell.SecondaryRatio = clampedSecondaryRatio;
                cell.Amount = MathF.Min(MaxCellAmount, clampedAmount * amountFactor);
                cell.Density = Math.Clamp(clampedDensity * densityFactor, 0.2f, MaxCellDensity);
                cellsInfused++;
            }
        }

        return new AuraFieldSpawnResult(
            ZoneId: normalizedZone,
            Aspect: normalizedAspect,
            X: MathF.Round(centerX, 2),
            Y: MathF.Round(centerY, 2),
            Radius: MathF.Round(clampedRadius, 1),
            AmountPerCell: MathF.Round(clampedAmount, 1),
            Density: MathF.Round(clampedDensity, 2),
            CellsInfused: cellsInfused,
            SecondaryAspect: normalizedSecondary,
            Z: cellZ);
    }

    /// <summary>
    /// Samples all active, non-depleted Vital Aura cells across the 3D chunk neighborhood
    /// (viewer's elevation band plus adjacent visible elevation bands) for Copper Sight rendering.
    /// </summary>
    public IReadOnlyList<VitalAuraCell> SampleNeighborhood(
        string zoneId,
        ChunkCoord center,
        int radius = 1,
        float viewerZ = 0f)
    {
        var cells = new List<VitalAuraCell>();
        var viewerCellZ = ToCellZ(viewerZ);
        var minZ = Math.Min(0, viewerCellZ - 1);
        var maxZ = Math.Max(2, viewerCellZ + 1);

        // Always include Z = 0 baseline plus the player's current & adjacent vertical bands (-1..+2 or around viewerZ)
        var zLevels = new HashSet<int> { 0, viewerCellZ, viewerCellZ - 1, viewerCellZ + 1 };
        if (string.Equals(zoneId, "StartingValley_Center", StringComparison.OrdinalIgnoreCase))
        {
            zLevels.Add(-1);
            zLevels.Add(1);
            zLevels.Add(2);
        }

        var minCellX = (center.X - radius) * CellsPerChunkAxis;
        var maxCellX = (center.X + radius + 1) * CellsPerChunkAxis - 1;
        var minCellY = (center.Y - radius) * CellsPerChunkAxis;
        var maxCellY = (center.Y + radius + 1) * CellsPerChunkAxis - 1;

        // Also include any custom-spawned Z levels present in the dictionary inside this neighborhood
        foreach (var kv in _cells)
        {
            if (string.Equals(kv.Key.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) &&
                kv.Key.CellX >= minCellX && kv.Key.CellX <= maxCellX &&
                kv.Key.CellY >= minCellY && kv.Key.CellY <= maxCellY &&
                kv.Value.Amount >= MinVisibleAmount &&
                kv.Value.Density >= MinVisibleDensity)
            {
                zLevels.Add(kv.Key.CellZ);
            }
        }

        foreach (var cellZ in zLevels)
        {
            if (cellZ < minZ - 2 || cellZ > maxZ + 2)
            {
                continue;
            }

            for (var cy = center.Y - radius; cy <= center.Y + radius; cy++)
            {
                for (var cx = center.X - radius; cx <= center.X + radius; cx++)
                {
                    var baseCellX = cx * CellsPerChunkAxis;
                    var baseCellY = cy * CellsPerChunkAxis;

                    for (var iy = 0; iy < CellsPerChunkAxis; iy++)
                    {
                        for (var ix = 0; ix < CellsPerChunkAxis; ix++)
                        {
                            var cellX = baseCellX + ix;
                            var cellY = baseCellY + iy;
                            var cell = GetOrSeedCell(zoneId, cellX, cellY, cellZ);

                            if (cell.Amount >= MinVisibleAmount && cell.Density >= MinVisibleDensity)
                            {
                                cells.Add(new VitalAuraCell(
                                    CenterX: (cellX + 0.5f) * CellSize,
                                    CenterY: (cellY + 0.5f) * CellSize,
                                    CellSize: CellSize,
                                    Aspect: cell.Aspect,
                                    Density: MathF.Round(cell.Density, 2),
                                    Amount: MathF.Round(cell.Amount, 1),
                                    SecondaryAspect: cell.SecondaryAspect,
                                    SecondaryRatio: MathF.Round(cell.SecondaryRatio, 2),
                                    CenterZ: cellZ));
                            }
                        }
                    }
                }
            }
        }

        return cells;
    }

    private static int ToCellCoord(float value) => (int)MathF.Floor(value / CellSize);

    public static int ToCellZ(float z) => (int)MathF.Round(z);

    private MutableAuraCell GetOrSeedCell(string zoneId, int cellX, int cellY, int cellZ)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var key = new AuraCellKey(normalizedZone, cellX, cellY, cellZ);
        if (_cells.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var seeded = ComputeBaselineCell(normalizedZone, cellX, cellY, cellZ);
        _cells[key] = seeded;
        return seeded;
    }

    private static MutableAuraCell ComputeBaselineCell(string zoneId, int cellX, int cellY, int cellZ)
    {
        var x = (cellX + 0.5f) * CellSize;
        var y = (cellY + 0.5f) * CellSize;
        var zoneMultiplier = GetZoneAmbientMultiplier(zoneId);

        string bestAspect = AuraAspects.Pure;
        float bestDensity = 0f;
        float bestAmount = 0f;

        // 1. Handcrafted landmarks in StartingValley_Center (scoped to their exact CellZ elevation!).
        if (string.Equals(zoneId, "StartingValley_Center", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var landmark in StartingValleyLandmarks)
            {
                if (landmark.CellZ != cellZ)
                {
                    continue;
                }

                var dx = x - landmark.X;
                var dy = y - landmark.Y;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist < landmark.Radius)
                {
                    var falloff = 1f - (dist / landmark.Radius);
                    var density = landmark.PeakDensity * (0.45f + 0.55f * falloff);
                    var amount = landmark.PeakAmount * falloff * (0.35f + 0.65f * falloff);
                    if (amount > bestAmount)
                    {
                        bestAspect = landmark.Aspect;
                        bestDensity = density;
                        bestAmount = amount;
                    }
                }
            }
        }

        // 2. Deterministic procedural pockets across outer chunks on ground level (Z = 0).
        var chunk = ChunkCoord.FromPosition(x, y);
        if (cellZ == 0 && (chunk.X != 0 || chunk.Y != 0))
        {
            var hash = ComputeChunkHash(zoneId, chunk.X, chunk.Y);
            var pocketAspect = AuraAspects.WorldAuraAspects[(int)(hash % (uint)AuraAspects.WorldAuraAspects.Count)];
            var localX = ((hash >> 4) % 10) + 3f;
            var localY = ((hash >> 10) % 10) + 3f;
            var centerX = chunk.X * ChunkCoord.ChunkSize + localX;
            var centerY = chunk.Y * ChunkCoord.ChunkSize + localY;
            var dx = x - centerX;
            var dy = y - centerY;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            const float radius = 6.5f;

            if (dist < radius)
            {
                var falloff = 1f - (dist / radius);
                var density = Math.Clamp(0.95f * (0.45f + 0.55f * falloff) * MathF.Max(1f, zoneMultiplier), 0f, MaxCellDensity);
                // Substantial natural aura reservoirs (1,400–2,200 peak per cell) so pockets last through sustained cycling.
                var pocketPeakAmount = 1400f + ((hash >> 16) % 9) * 100f;
                var amount = pocketPeakAmount * falloff * (0.45f + 0.55f * falloff) * MathF.Max(1f, zoneMultiplier);
                if (amount > bestAmount)
                {
                    bestAspect = pocketAspect;
                    bestDensity = density;
                    bestAmount = amount;
                }
            }
        }

        if (bestAmount < MinVisibleAmount || bestDensity < MinVisibleDensity)
        {
            return new MutableAuraCell(AuraAspects.Pure, 0f, 0f);
        }

        return new MutableAuraCell(bestAspect, Math.Clamp(bestDensity, 0f, MaxCellDensity), bestAmount);
    }

    private static float GetZoneAmbientMultiplier(string zoneId) =>
        string.Equals(zoneId, "StartingValley_Center", StringComparison.OrdinalIgnoreCase)
            ? 0.2f
            : 1.0f;

    private static uint ComputeChunkHash(string zoneId, int cx, int cy)
    {
        unchecked
        {
            uint hash = 2166136261u;
            foreach (var ch in zoneId)
            {
                hash = (hash ^ ch) * 16777619u;
            }
            hash = (hash ^ (uint)cx) * 16777619u;
            hash = (hash ^ (uint)cy) * 16777619u;
            return hash;
        }
    }

    private readonly record struct AuraCellKey(string ZoneId, int CellX, int CellY, int CellZ);

    private sealed class AuraCellKeyComparer : IEqualityComparer<AuraCellKey>
    {
        public static readonly AuraCellKeyComparer Instance = new();

        public bool Equals(AuraCellKey x, AuraCellKey y) =>
            x.CellX == y.CellX &&
            x.CellY == y.CellY &&
            x.CellZ == y.CellZ &&
            string.Equals(x.ZoneId, y.ZoneId, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(AuraCellKey obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.ZoneId),
                obj.CellX,
                obj.CellY,
                obj.CellZ);
    }

    private sealed class MutableAuraCell(string aspect, float density, float amount)
    {
        public string Aspect { get; set; } = aspect;
        public string? SecondaryAspect { get; set; }
        public float SecondaryRatio { get; set; }
        public float Density { get; set; } = density;
        public float Amount { get; set; } = amount;

        public AuraSample ToSample() => new(Aspect, Density, Amount, SecondaryAspect, SecondaryRatio);
    }
}
