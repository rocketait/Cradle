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
    float Z = 0f,
    Guid? SourceId = null,
    string? Name = null);

/// <summary>
/// Instance-scoped, fully data-driven 3D spatial Vital Aura field per zone and 4x4-unit world cell.
/// Holds ZERO hardcoded world aura coordinates at runtime: all ambient aura is driven exclusively by
/// SQL-persisted <see cref="WorldAuraSource"/> records (landmarks, future placed items/props such as
/// campfires or sword shrines, and admin fields) plus dynamic Madra released from cast techniques.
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

    private readonly Dictionary<Guid, WorldAuraSource> _sources = new();
    private readonly Dictionary<AuraCellKey, MutableAuraCell> _cells = new(AuraCellKeyComparer.Instance);

    public int SourceCount => _sources.Count;

    /// <summary>
    /// Replaces all active aura sources (e.g., when hydrating from SQL <c>dbo.AuraSources</c> on server startup)
    /// and clears cached baseline cells so the world immediately reflects SQL state.
    /// </summary>
    public void LoadSources(IEnumerable<WorldAuraSource> sources)
    {
        _sources.Clear();
        _cells.Clear();

        foreach (var source in sources)
        {
            if (source is null || !AuraAspects.IsValidWorldAura(source.Aspect))
            {
                continue;
            }

            var copy = NormalizeSource(source);
            _sources[copy.Id] = copy;
        }
    }

    public IReadOnlyList<WorldAuraSource> GetSources(string? zoneId = null)
    {
        var query = _sources.Values.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(zoneId))
        {
            var normalized = zoneId.Trim();
            query = query.Where(s => string.Equals(s.ZoneId, normalized, StringComparison.OrdinalIgnoreCase));
        }

        return query
            .OrderBy(s => s.ZoneId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Z)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(s => s.Clone())
            .ToArray();
    }

    /// <summary>
    /// Registers or updates a live aura source (e.g., placing a campfire/sword rack or saving an Admin aura field)
    /// and refreshes cells within its footprint.
    /// </summary>
    public WorldAuraSource UpsertSource(WorldAuraSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var copy = NormalizeSource(source);

        if (_sources.TryGetValue(copy.Id, out var previous))
        {
            InvalidateSourceCells(previous);
        }

        _sources[copy.Id] = copy;
        InvalidateSourceCells(copy);
        return copy.Clone();
    }

    /// <summary>
    /// Removes an aura source (e.g., picking up a sword shrine, extinguishing a fire, or deleting in Admin)
    /// and immediately clears/recomputes its cells.
    /// </summary>
    public bool RemoveSource(Guid sourceId)
    {
        if (!_sources.Remove(sourceId, out var removed))
        {
            return false;
        }

        InvalidateSourceCells(removed);
        return true;
    }

    /// <summary>
    /// Gradually regenerates depleted cells around active physical sources with <see cref="WorldAuraSource.RegenPerSecond"/> &gt; 0.
    /// </summary>
    public void StepRegeneration(float dt)
    {
        if (dt <= 0f || _sources.Count == 0 || _cells.Count == 0)
        {
            return;
        }

        foreach (var source in _sources.Values)
        {
            if (!source.IsActive || source.RegenPerSecond <= 0f)
            {
                continue;
            }

            var cellZ = ToCellZ(source.Z);
            var minCellX = ToCellCoord(source.X - source.Radius);
            var maxCellX = ToCellCoord(source.X + source.Radius);
            var minCellY = ToCellCoord(source.Y - source.Radius);
            var maxCellY = ToCellCoord(source.Y + source.Radius);

            for (var cy = minCellY; cy <= maxCellY; cy++)
            {
                for (var cx = minCellX; cx <= maxCellX; cx++)
                {
                    var key = new AuraCellKey(source.ZoneId, cx, cy, cellZ);
                    if (!_cells.TryGetValue(key, out var cell))
                    {
                        continue;
                    }

                    var baseline = ComputeSourceContribution(source, cx, cy);
                    if (baseline.Amount < MinVisibleAmount || baseline.Density < MinVisibleDensity)
                    {
                        continue;
                    }

                    if (cell.Amount < baseline.Amount)
                    {
                        if (cell.Amount <= MinUsableAmount || cell.Density < MinVisibleDensity)
                        {
                            cell.Aspect = baseline.Aspect;
                            cell.SecondaryAspect = baseline.SecondaryAspect;
                            cell.SecondaryRatio = baseline.SecondaryRatio;
                            cell.Density = baseline.Density;
                        }

                        if (string.Equals(cell.Aspect, baseline.Aspect, StringComparison.OrdinalIgnoreCase))
                        {
                            cell.Amount = MathF.Min(baseline.Amount, cell.Amount + source.RegenPerSecond * dt);
                            cell.Density = MathF.Max(cell.Density, baseline.Density);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Samples the live Vital Aura aspect, density, and remaining amount at 3D coordinates (x, y, relativeZ).
    /// </summary>
    public AuraSample SampleAt(string zoneId, float x, float y, float z = 0f)
    {
        var cell = GetOrSeedCell(zoneId, ToCellCoord(x), ToCellCoord(y), ToCellZ(z));
        return cell.ToSample();
    }

    /// <summary>
    /// Draws up to <paramref name="requestedAmount"/> units of Vital Aura out of the cell at (x, y, relativeZ).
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
    /// Admin tool: spawns or refills a circular Vital Aura field centered at (centerX, centerY, centerZ)
    /// with the specified primary aspect, optional secondary aspect, radius, amount, and density.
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
        float centerZ = 0f,
        Guid? sourceId = null,
        string? name = null)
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
            Z: cellZ,
            SourceId: sourceId,
            Name: name);
    }

    /// <summary>
    /// Samples all active, non-depleted Vital Aura cells across the 3D chunk neighborhood
    /// for Copper Sight rendering, driven strictly by loaded SQL <see cref="WorldAuraSource"/> records
    /// and live dynamic cells.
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

        var minCellX = (center.X - radius) * CellsPerChunkAxis;
        var maxCellX = (center.X + radius + 1) * CellsPerChunkAxis - 1;
        var minCellY = (center.Y - radius) * CellsPerChunkAxis;
        var maxCellY = (center.Y + radius + 1) * CellsPerChunkAxis - 1;

        // Collect all vertical Z bands that actually contain an active source or dynamic cell in this zone.
        var zLevels = new HashSet<int> { 0, viewerCellZ };
        foreach (var source in _sources.Values)
        {
            if (source.IsActive && string.Equals(source.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
            {
                zLevels.Add(ToCellZ(source.Z));
            }
        }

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
                                var worldCenterX = (cellX + 0.5f) * CellSize;
                                var worldCenterY = (cellY + 0.5f) * CellSize;
                                var worldCenterZ = MathF.Round(
                                    TerrainHeightmap.EvaluateBaseZ(zoneId, worldCenterX, worldCenterY) + cellZ,
                                    2);
                                cells.Add(new VitalAuraCell(
                                    CenterX: worldCenterX,
                                    CenterY: worldCenterY,
                                    CellSize: CellSize,
                                    Aspect: cell.Aspect,
                                    Density: MathF.Round(cell.Density, 2),
                                    Amount: MathF.Round(cell.Amount, 1),
                                    SecondaryAspect: cell.SecondaryAspect,
                                    SecondaryRatio: MathF.Round(cell.SecondaryRatio, 2),
                                    CenterZ: worldCenterZ));
                            }
                        }
                    }
                }
            }
        }

        return cells;
    }

    /// <summary>
    /// Builds the initial starter Sacred Valley <see cref="WorldAuraSource"/> seed set used ONCE when
    /// <c>dbo.AuraSources</c> is empty on first database boot (or in standalone unit tests).
    /// After seeding, SQL is the sole source of truth and rows can be freely edited or deleted.
    /// </summary>
    public static IReadOnlyList<WorldAuraSource> BuildStarterValleySources(string zoneId = "StartingValley_Center")
    {
        var now = DateTime.UtcNow;
        var normalized = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();

        WorldAuraSource Make(
            string name,
            string kind,
            float x,
            float y,
            float z,
            string aspect,
            float density,
            float amount,
            float radius,
            float regenPerSecond = 0.8f) => new()
        {
            Id = Guid.NewGuid(),
            ZoneId = normalized,
            Name = name,
            SourceKind = kind,
            X = x,
            Y = y,
            Z = z,
            Aspect = aspect,
            PeakDensity = density,
            PeakAmount = amount,
            Radius = radius,
            RegenPerSecond = regenPerSecond,
            IsActive = true,
            UpdatedAt = now
        };

        return
        [
            Make("Valley Hearth Brazier", "Prop", 11f, 6f, 0f, AuraAspects.Fire, 0.95f, 1800f, 6.5f),
            Make("Azure Spirit Spring", "Landmark", -8f, -10f, 0f, AuraAspects.Water, 0.92f, 1700f, 6.5f),
            Make("Weathered Blade Cairn", "Prop", 16f, -10f, 0f, AuraAspects.Sword, 0.96f, 1800f, 6.5f),
            Make("Mossy Stone Outcrop", "Landmark", -15f, -2f, 0f, AuraAspects.Earth, 0.88f, 1600f, 6.5f),
            Make("Breezy Meadow Knoll", "Landmark", 2f, 14f, 0f, AuraAspects.Wind, 0.90f, 1650f, 6.5f),
            Make("Ancient Spirit Grove", "Landmark", -2f, -16f, 0f, AuraAspects.Life, 0.92f, 1700f, 6.5f),
            Make("Standing Monolith", "Landmark", 19f, 15f, 0f, AuraAspects.Force, 0.94f, 1750f, 6.5f),

            // Multi-elevation Pavilion sources (Cellar Earth Vein, 2nd-Floor Sword Rack, Watchtower Wind Chime)
            Make("Cellar Earth Vein", "Landmark", 3f, -7f, -1f, AuraAspects.Earth, 1.25f, 2200f, 5.5f, 1.2f),
            Make("Pavilion Sword Rack", "Prop", 7f, -5f, 1f, AuraAspects.Sword, 1.12f, 2000f, 6.0f, 1.0f),
            Make("Watchtower Wind Chime", "Prop", 4.5f, -7.5f, 2f, AuraAspects.Wind, 1.22f, 2100f, 5.5f, 1.2f)
        ];
    }

    private static int ToCellCoord(float value) => (int)MathF.Floor(value / CellSize);

    public static int ToCellZ(float z) => (int)MathF.Round(z);

    private static WorldAuraSource NormalizeSource(WorldAuraSource source)
    {
        var copy = source.Clone();
        if (copy.Id == Guid.Empty)
        {
            copy.Id = Guid.NewGuid();
        }
        copy.ZoneId = string.IsNullOrWhiteSpace(copy.ZoneId) ? "StartingValley_Center" : copy.ZoneId.Trim();
        copy.Name = string.IsNullOrWhiteSpace(copy.Name) ? $"{copy.Aspect} Source" : copy.Name.Trim();
        copy.SourceKind = string.IsNullOrWhiteSpace(copy.SourceKind) ? "Landmark" : copy.SourceKind.Trim();
        copy.Aspect = AuraAspects.Normalize(copy.Aspect);
        copy.Radius = Math.Clamp(copy.Radius, 2f, 32f);
        copy.PeakDensity = Math.Clamp(copy.PeakDensity, 0.2f, MaxCellDensity);
        copy.PeakAmount = Math.Clamp(copy.PeakAmount, 5f, MaxCellAmount);
        copy.RegenPerSecond = Math.Clamp(copy.RegenPerSecond, 0f, 250f);

        if (!string.IsNullOrWhiteSpace(copy.SecondaryAspect) && AuraAspects.IsValidWorldAura(copy.SecondaryAspect))
        {
            var sec = AuraAspects.Normalize(copy.SecondaryAspect);
            if (!string.Equals(sec, copy.Aspect, StringComparison.OrdinalIgnoreCase) &&
                !AuraAspects.AreOpposites(copy.Aspect, sec))
            {
                copy.SecondaryAspect = sec;
                copy.SecondaryRatio = Math.Clamp(copy.SecondaryRatio, 0.15f, 0.50f);
            }
            else
            {
                copy.SecondaryAspect = null;
                copy.SecondaryRatio = 0f;
            }
        }
        else
        {
            copy.SecondaryAspect = null;
            copy.SecondaryRatio = 0f;
        }

        return copy;
    }

    private void InvalidateSourceCells(WorldAuraSource source)
    {
        var cellZ = ToCellZ(source.Z);
        var minCellX = ToCellCoord(source.X - source.Radius) - 1;
        var maxCellX = ToCellCoord(source.X + source.Radius) + 1;
        var minCellY = ToCellCoord(source.Y - source.Radius) - 1;
        var maxCellY = ToCellCoord(source.Y + source.Radius) + 1;

        for (var cy = minCellY; cy <= maxCellY; cy++)
        {
            for (var cx = minCellX; cx <= maxCellX; cx++)
            {
                _cells.Remove(new AuraCellKey(source.ZoneId, cx, cy, cellZ));
            }
        }
    }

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

    private MutableAuraCell ComputeBaselineCell(string zoneId, int cellX, int cellY, int cellZ)
    {
        string bestAspect = AuraAspects.Pure;
        string? bestSecondary = null;
        float bestSecondaryRatio = 0f;
        float bestDensity = 0f;
        float bestAmount = 0f;

        foreach (var source in _sources.Values)
        {
            if (!source.IsActive ||
                !string.Equals(source.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) ||
                ToCellZ(source.Z) != cellZ)
            {
                continue;
            }

            var contrib = ComputeSourceContribution(source, cellX, cellY);
            if (contrib.Amount > bestAmount)
            {
                bestAspect = contrib.Aspect;
                bestSecondary = contrib.SecondaryAspect;
                bestSecondaryRatio = contrib.SecondaryRatio;
                bestDensity = contrib.Density;
                bestAmount = contrib.Amount;
            }
        }

        if (bestAmount < MinVisibleAmount || bestDensity < MinVisibleDensity)
        {
            return new MutableAuraCell(AuraAspects.Pure, 0f, 0f);
        }

        return new MutableAuraCell(bestAspect, Math.Clamp(bestDensity, 0f, MaxCellDensity), bestAmount)
        {
            SecondaryAspect = bestSecondary,
            SecondaryRatio = bestSecondaryRatio
        };
    }

    private static AuraSample ComputeSourceContribution(WorldAuraSource source, int cellX, int cellY)
    {
        var x = (cellX + 0.5f) * CellSize;
        var y = (cellY + 0.5f) * CellSize;
        var centerCellX = ToCellCoord(source.X);
        var centerCellY = ToCellCoord(source.Y);
        var dx = x - source.X;
        var dy = y - source.Y;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        var isCenter = cellX == centerCellX && cellY == centerCellY;

        if (!isCenter && dist >= source.Radius)
        {
            return new AuraSample(AuraAspects.Pure, 0f, 0f);
        }

        var falloff = isCenter ? 1f : Math.Clamp(1f - (dist / source.Radius), 0f, 1f);
        var density = source.PeakDensity * (0.45f + 0.55f * falloff);
        var amount = source.PeakAmount * (isCenter ? 1f : falloff * (0.35f + 0.65f * falloff));
        return new AuraSample(
            source.Aspect,
            Math.Clamp(density, 0f, MaxCellDensity),
            MathF.Min(MaxCellAmount, amount),
            source.SecondaryAspect,
            source.SecondaryRatio);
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
