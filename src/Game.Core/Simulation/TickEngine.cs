using System.Linq;
using Game.Core.Models;
using Game.Core.Rules;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Instance-scoped authoritative simulation loop, spatial chunk index, Sacred Arts core cycling engine,
/// Striker effect runner, and active session tracker. Uses <see cref="PeriodicTimer"/> with zero static state.
/// </summary>
public sealed partial class TickEngine
{
    public const int MinTickRatePerSecond = 1;
    public const int MaxTickRatePerSecond = 60;

    // Baseline tuning constants (modulated by per-character stats stored on PlayerCharacter).
    // Meditative Cradle pacing: players spend 25–45+ seconds (20–35+ rhythmic breaths) per fill or focus session.
    private const float OverchargeBaseGrowthPerSecond = 0.32f;// Base MadraMax growth/sec when freshly overcharging
    private const float UnderchargeBaseGrowthPerSecond = 0.25f;// Base MadraMax growth/sec while freshly in negative deficit
    private const float UnderchargeCastGrowthBurst = 0.25f;   // Immediate MadraMax stretch when plunging negative via cast
    private const float OverchargeFatiguePerSecond = 0.028f;  // Slows overcharge growth until core swings below threshold
    private const float UnderchargeFatiguePerSecond = 0.035f; // Slows deficit growth until core swings above threshold
    private const float UnderchargeCastFatigueBurst = 0.10f;
    private const float MaxCoreCapacityCap = 500f;
    private const float BasePassiveMadraRegenScale = 0.5f;     // Re-baselined meditative passive core trickle
    private const float BaseCyclingIntakeScale = 2.0f;         // Re-baselined cycling intake multiplier
    private const float BaseCycleAuraDrawPerSecond = 1.6f;     // Aura units consumed from the local cell per second (scaled by BaseCyclingIntakeScale)
    private const float OpposedAuraDrawPerSecond = 0.35f;      // Minimal rejected draw when cycling opposite aura
    private const float DepletedGroundCycleMadraPerSec = 0.15f;// Bare trace trickle when cycling empty ground
    private const float CoreRegenCapacityRatio = 0.0008f;
    private const float FocusMadraCostPerSecond = 2.0f;
    private const float FocusDensityGainPerSecond = 0.125f;    // Re-baselined meditative core compression rate
    private const float PureShiftPerSecond = 1.8f;
    private const float AspectShiftPerSecond = 0.65f;
    private const float AttunementDecayPerSecond = 1.5f;
    private const float BurnLockoutSeconds = 10.0f;

    // Placeholder default Striker technique constants
    public const float StrikerMadraCost = 18f;
    public const float StrikerAuraReleaseAmount = 10f;        // Released Vital Aura (< StrikerMadraCost) on cast
    private const float StrikerBaseStrainCost = 10f;
    private const float StrikerDeficitStrainCost = 42f;       // Negative Madra inflicts far more strain than anything else
    private const float StrikerCooldownSeconds = 0.65f;
    private const float StrikerEffectDurationSeconds = 0.45f;
    private const float MeleeSwingEffectDurationSeconds = 0.32f;

    // Multi-core splitting & rapid-switch constants
    public const int MaxCoresPerCharacter = CoreSplitRules.MaxCoresPerCharacter;
    public const int MaxTechniquesPerCharacter = 8;
    public const float MinMadraMaxToSplit = CoreSplitRules.MinMadraMaxToSplit;
    private const float CoreSwitchWindowSeconds = 3.5f;       // Rapid-switch strain decays across this window
    private const float CoreSplitStrainCost = 25f;
    private const float PurifyProgressPerSecond = 0.032f;     // Core purification rate when using Refining Filter
    private const float RulerAuraConsumeAmount = 25f;         // Ambient Vital Aura consumed when casting a Ruler technique

    private readonly object _simLock = new();
    private readonly Dictionary<string, SimulatedPlayer> _players = new(StringComparer.Ordinal);
    private readonly List<ActiveStrikerEffect> _activeEffects = new();
    private readonly List<ActiveForgedConstruct> _forgedConstructs = new();
    private readonly List<ActiveRulerZone> _rulerZones = new();
    private readonly List<ActiveWorldFieldEffect> _worldFields = new();
    private readonly List<ActiveDamageEvent> _damageEvents = new();
    private readonly Random _fieldRng = new(91001);
    private readonly List<WorldTile> _dirtyUpsertedTiles = new();
    private readonly List<(string ZoneId, int TileX, int TileY, float Z)> _dirtyDeletedTiles = new();
    private readonly List<TerrainVertex> _dirtyTerrainVertices = new();
    /// <summary>
    /// Bumped for bulk/structural refreshes (map load, terrain sculpt). Incremental tile edits use
    /// <see cref="_tilePatches"/> instead so Wei does not full-TileStream on every mutation.
    /// </summary>
    private long _worldGeometryVersion;
    /// <summary>Monotonic epoch for dirty tile upserts/deletes destined for client patches.</summary>
    private long _tilePatchEpoch;
    private readonly Dictionary<TilePatchKey, (long Version, WorldTileSnapshot Snapshot)> _tilePatches = new();
    private readonly SpatialGrid _spatialGrid = new();
    private readonly VitalAuraField _auraField;
    private readonly StageRuleSetRegistry _stageRules;
    private readonly WorldMap _worldMap;
    private readonly ChunkWorldLayer _chunkWorld;
    private GameTuningOptions _tuning = GameTuningOptions.Default;
    private IReadOnlyDictionary<string, SkillTuningEntry> _skillTuning =
        SkillTuningStore.FromConfigDictionary(null);
    private int _tickRatePerSecond;
    private long _currentTick;
    private float _floraGrowthAccumulator;
    private float _thornvinePulseTimer;

    public TickEngine(
        int tickRatePerSecond = 30,
        StageRuleSetRegistry? stageRules = null,
        VitalAuraField? auraField = null,
        WorldMap? worldMap = null)
    {
        ValidateTickRate(tickRatePerSecond);
        _tickRatePerSecond = tickRatePerSecond;
        StartedAt = DateTime.UtcNow;
        _stageRules = stageRules ?? new StageRuleSetRegistry();
        if (auraField is not null)
        {
            _auraField = auraField;
        }
        else
        {
            _auraField = new VitalAuraField();
            _auraField.LoadSources(VitalAuraField.BuildStarterValleySources());
        }
        if (worldMap is not null)
        {
            _worldMap = worldMap;
        }
        else
        {
            _worldMap = new WorldMap();
            _worldMap.LoadTiles(WorldMap.BuildStarterValleyTiles());
        }

        _chunkWorld = new ChunkWorldLayer();
        _worldMap.BindChunkWorld(_chunkWorld);

        InitializeDefaultInventoryCatalog();
        InitializeStarterNpcsLocked();
    }

    public ChunkWorldLayer ChunkWorld => _chunkWorld;

    /// <summary>
    /// Applies SQL <c>ChunkWorld:*</c> placement/edge overrides onto the live layer (startup + admin reload).
    /// </summary>
    public void LoadChunkWorldEditsFromConfigs(IReadOnlyDictionary<string, string>? configs)
    {
        lock (_simLock)
        {
            _chunkWorld.ResetToCatalog();
            ChunkWorldEditStore.ApplyToLayer(_chunkWorld, configs);
            _worldGeometryVersion++;
        }
    }

    public Dictionary<string, string> ExportChunkWorldEditsToConfigs()
    {
        lock (_simLock)
        {
            return ChunkWorldEditStore.ToConfigDictionary(_chunkWorld.Placements, _chunkWorld.EdgeLinks);
        }
    }

    public bool TryNudgeZoneOrigin(
        string zoneId,
        float deltaGX,
        float deltaGY,
        bool shiftLinkedEdges,
        out string message)
    {
        lock (_simLock)
        {
            if (!_chunkWorld.NudgePlacement(zoneId, deltaGX, deltaGY, shiftLinkedEdges))
            {
                message = $"Unknown zone '{zoneId}'.";
                return false;
            }

            _worldGeometryVersion++;
            message = $"Nudged {zoneId} by ({deltaGX:0.###}, {deltaGY:0.###}).";
            return true;
        }
    }

    public bool TrySetZoneOrigin(
        string zoneId,
        float originGX,
        float originGY,
        bool shiftLinkedEdges,
        out string message)
    {
        lock (_simLock)
        {
            if (!_chunkWorld.SetPlacementOrigin(zoneId, originGX, originGY, shiftLinkedEdges))
            {
                message = $"Unknown zone '{zoneId}'.";
                return false;
            }

            _worldGeometryVersion++;
            message = $"Set {zoneId} origin to ({originGX:0.###}, {originGY:0.###}).";
            return true;
        }
    }

    public bool TryNudgeEdge(string label, float deltaGX, float deltaGY, out string message)
    {
        lock (_simLock)
        {
            if (!_chunkWorld.NudgeEdge(label, deltaGX, deltaGY))
            {
                message = $"Unknown edge '{label}'.";
                return false;
            }

            _worldGeometryVersion++;
            message = $"Nudged edge {label} by ({deltaGX:0.###}, {deltaGY:0.###}).";
            return true;
        }
    }

    public bool TryUpdateEdge(
        string label,
        float minGX,
        float maxGX,
        float minGY,
        float maxGY,
        bool? isWalkable,
        out string message)
    {
        lock (_simLock)
        {
            if (!_chunkWorld.UpdateEdge(label, minGX, maxGX, minGY, maxGY, isWalkable))
            {
                message = $"Unknown edge '{label}'.";
                return false;
            }

            _worldGeometryVersion++;
            var walk = isWalkable is null
                ? ""
                : isWalkable.Value
                    ? " (walkable)"
                    : " (blocked)";
            message = $"Updated edge {label}{walk}.";
            return true;
        }
    }

    public bool TrySetEdgeWalkable(string label, bool isWalkable, out string message)
    {
        lock (_simLock)
        {
            if (!_chunkWorld.SetEdgeWalkable(label, isWalkable))
            {
                message = $"Unknown edge '{label}'.";
                return false;
            }

            message = isWalkable
                ? $"Edge {label} marked walkable."
                : $"Edge {label} marked blocked (cliff).";
            return true;
        }
    }

    public void ResetChunkWorldEdits()
    {
        lock (_simLock)
        {
            _chunkWorld.ResetToCatalog();
            _worldGeometryVersion++;
        }
    }

    /// <summary>
    /// Triggers edge-height bake (all edges or one label). Returns sculpted vertices for SQL upsert.
    /// </summary>
    public IReadOnlyList<TerrainVertex> BakeEdgeHeights(string? edgeLabel = null)
    {
        lock (_simLock)
        {
            var vertices = _worldMap.BakeClanEdgeHeightsCollecting(edgeLabel);
            _worldGeometryVersion++;
            return vertices;
        }
    }

    public IReadOnlyList<EdgeHeightSample> PreviewEdgeHeightDeltas(string? edgeLabel = null)
    {
        lock (_simLock)
        {
            return _worldMap.SampleEdgeHeightDeltas(edgeLabel);
        }
    }

    public float GetMaxEdgeHeightDelta()
    {
        lock (_simLock)
        {
            return _worldMap.MaxClanEdgeHeightDelta();
        }
    }

    /// <summary>
    /// Debug teleport: move an online character to an edge midpoint (hard zone transfer onto ZoneA).
    /// </summary>
    public bool TryAdminTeleportToEdge(
        string edgeLabel,
        string? characterName,
        out string message)
    {
        message = "Not found.";
        if (string.IsNullOrWhiteSpace(edgeLabel))
        {
            message = "Edge label is required.";
            return false;
        }

        lock (_simLock)
        {
            if (!_chunkWorld.TryGetEdge(edgeLabel, out var edge))
            {
                message = $"Unknown edge '{edgeLabel}'.";
                return false;
            }

            SimulatedPlayer? target = null;
            if (!string.IsNullOrWhiteSpace(characterName))
            {
                var want = characterName.Trim();
                target = _players.Values.FirstOrDefault(p =>
                    string.Equals(p.Character.Name, want, StringComparison.OrdinalIgnoreCase));
                if (target is null)
                {
                    message = $"No online character named '{want}'.";
                    return false;
                }
            }
            else
            {
                target = _players.Values.FirstOrDefault();
                if (target is null)
                {
                    message = "No online players to teleport.";
                    return false;
                }
            }

            var midX = edge.MidGX;
            var midY = edge.MidGY;
            // Arrive slightly inside ZoneA so membership resolves cleanly.
            if (edge.IsHorizontal)
            {
                if (_chunkWorld.TryGetPlacement(edge.ZoneA, out var placeA))
                {
                    midY += placeA.OriginGY >= midY ? 0.6f : -0.6f;
                }
            }
            else if (edge.IsVertical)
            {
                if (_chunkWorld.TryGetPlacement(edge.ZoneA, out var placeA))
                {
                    midX += placeA.OriginGX >= midX ? 0.6f : -0.6f;
                }
            }

            if (!_chunkWorld.TryGetPlacement(edge.ZoneA, out var arrivePlacement))
            {
                message = $"Missing placement for edge ZoneA '{edge.ZoneA}'.";
                return false;
            }

            var localX = arrivePlacement.ToLocalX(midX);
            var localY = arrivePlacement.ToLocalY(midY);
            ApplyZoneTransferLocked(target, edge.ZoneA, localX, localY);
            message =
                $"Teleported {target.Character.Name} to {edge.Label} near ({midX:0.#}, {midY:0.#}) in {edge.ZoneA}.";
            return true;
        }
    }

    /// <summary>
    /// Replaces the live in-memory 3D world tile map (e.g. when hydrating persisted tiles from SQL on server startup).
    /// </summary>
    public void LoadWorldTiles(IEnumerable<WorldTile> tiles)
    {
        lock (_simLock)
        {
            _worldMap.LoadTiles(tiles);
            SyncAuraFloraSourcesLocked();
            _worldGeometryVersion++;
        }
    }

    /// <summary>
    /// Rebuilds dynamic Vital Aura emitters for <see cref="WorldTileTypes.AuraTree"/> /
    /// <see cref="WorldTileTypes.SacredAuraTree"/> tiles (keyed by tile id).
    /// </summary>
    public void SyncAuraFloraSources()
    {
        lock (_simLock)
        {
            SyncAuraFloraSourcesLocked();
        }
    }

    /// <summary>
    /// Admin map builder operation: places, updates, or erases (when <c>Empty</c>) a tile at (zoneId, tileX, tileY, z).
    /// Returns the saved tile (or null if erased).
    /// </summary>
    public WorldTile? SetWorldTile(string zoneId, int tileX, int tileY, float z, string tileType)
    {
        lock (_simLock)
        {
            var placeZ = z;
            var normalized = WorldTileTypes.Normalize(tileType);
            if (WorldTileTypes.IsNaturalProp(normalized) &&
                !string.Equals(normalized, WorldTileTypes.Empty, StringComparison.Ordinal))
            {
                // Admin brush often paints at Z=0; ground outdoor flora onto the hillside.
                var groundZ = _worldMap.GetTerrainHeight(zoneId, tileX + 0.5f, tileY + 0.5f);
                placeZ = WorldTileTypes.SnapZ(
                    WorldTileTypes.ResolveGroundedPropZ(normalized, z, groundZ));
            }

            var placed = _worldMap.SetTile(zoneId, tileX, tileY, placeZ, tileType);
            if (string.Equals(WorldTileTypes.Normalize(tileType), WorldTileTypes.Empty, StringComparison.Ordinal))
            {
                QueueTileDeleteLocked(zoneId, tileX, tileY, placeZ);
            }
            else if (placed is not null)
            {
                QueueTileUpsertLocked(placed);
            }

            return placed;
        }
    }

    /// <summary>
    /// Replaces the live in-memory admin-sculpted terrain vertex overrides (loaded from SQL on server startup).
    /// </summary>
    public void LoadTerrainVertices(IEnumerable<TerrainVertex> vertices)
    {
        lock (_simLock)
        {
            _worldMap.LoadTerrainVertices(vertices);
            _worldMap.BakeClanEdgeHeights();
            _worldGeometryVersion++;
        }
    }

    /// <summary>
    /// Replaces all live Vital Aura sources with the authoritative set loaded from SQL (<c>dbo.AuraSources</c>).
    /// </summary>
    public void LoadAuraSources(IEnumerable<WorldAuraSource> sources)
    {
        lock (_simLock)
        {
            _auraField.LoadSources(sources);
        }
    }

    public IReadOnlyList<WorldAuraSource> GetAuraSources(string? zoneId = null)
    {
        lock (_simLock)
        {
            return _auraField.GetSources(zoneId);
        }
    }

    public WorldAuraSource UpsertAuraSource(WorldAuraSource source)
    {
        lock (_simLock)
        {
            return _auraField.UpsertSource(source);
        }
    }

    public bool RemoveAuraSource(Guid sourceId)
    {
        lock (_simLock)
        {
            return _auraField.RemoveSource(sourceId);
        }
    }

    /// <summary>
    /// Admin terrain sculpting operation (Raise, Lower, Flatten, or Reset) around integer vertex (centerX, centerY).
    /// Smoothly lifts/drops any outdoor player standing on the sculpted patch so nobody clips inside the hill.
    /// </summary>
    public (IReadOnlyList<TerrainVertex> Upserted, IReadOnlyList<(int X, int Y)> Removed) SculptTerrain(
        string zoneId,
        int centerX,
        int centerY,
        string mode,
        float targetZ)
    {
        lock (_simLock)
        {
            var result = _worldMap.SculptTerrain(zoneId, centerX, centerY, mode, targetZ);
            _worldGeometryVersion++;

            foreach (var player in _players.Values)
            {
                var ch = player.Character;
                if (!string.Equals(ch.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (MathF.Abs(ch.X - centerX) <= 2.2f && MathF.Abs(ch.Y - centerY) <= 2.2f)
                {
                    if (!_worldMap.TryFindSupportZGlobal(ch.X, ch.Y, ch.Z, out var adjustedZ))
                    {
                        adjustedZ = _worldMap.GetTerrainHeightGlobal(ch.X, ch.Y);
                    }
                    ch.Z = MathF.Round(adjustedZ, 3);
                    player.IsDirtyForPersistence = true;
                }
            }

            return result;
        }
    }

    /// <summary>
    /// Samples the continuous terrain elevation Z at (x, y) in the specified zone.
    /// </summary>
    public float SampleTerrainHeight(string zoneId, float x, float y)
    {
        lock (_simLock)
        {
            return _worldMap.GetTerrainHeight(zoneId, x, y);
        }
    }

    /// <summary>
    /// Drains tiles damaged/destroyed and terrain vertices cratered by combat abilities since the last checkpoint
    /// so <c>GameLoop</c> can persist world destruction cleanly to SQL.
    /// </summary>
    public (IReadOnlyList<WorldTile> UpsertedTiles, IReadOnlyList<(string ZoneId, int TileX, int TileY, float Z)> DeletedTiles, IReadOnlyList<TerrainVertex> SculptedVertices)
        DrainDirtyWorldGeometry()
    {
        lock (_simLock)
        {
            var upserted = _dirtyUpsertedTiles.Count > 0 ? _dirtyUpsertedTiles.ToArray() : Array.Empty<WorldTile>();
            var deleted = _dirtyDeletedTiles.Count > 0 ? _dirtyDeletedTiles.ToArray() : Array.Empty<(string, int, int, float)>();
            var vertices = _dirtyTerrainVertices.Count > 0 ? _dirtyTerrainVertices.ToArray() : Array.Empty<TerrainVertex>();
            _dirtyUpsertedTiles.Clear();
            _dirtyDeletedTiles.Clear();
            _dirtyTerrainVertices.Clear();
            return (upserted, deleted, vertices);
        }
    }

    private float GetAuraRelativeZ(PlayerCharacter ch)
    {
        if (_chunkWorld.TryGetPlacement(ch.ZoneId, out var placement))
        {
            var localX = placement.ToLocalX(ch.X);
            var localY = placement.ToLocalY(ch.Y);
            return ch.Z - _worldMap.GetTerrainHeight(ch.ZoneId, localX, localY);
        }

        return ch.Z - _worldMap.GetTerrainHeightGlobal(ch.X, ch.Y);
    }

    public int TickRatePerSecond => Volatile.Read(ref _tickRatePerSecond);

    public DateTime StartedAt { get; }

    public long CurrentTick => Interlocked.Read(ref _currentTick);

    public int ActivePlayerCount
    {
        get
        {
            lock (_simLock)
            {
                return _players.Count;
            }
        }
    }

    public double UptimeSeconds => Math.Max(0, (DateTime.UtcNow - StartedAt).TotalSeconds);

    public void SetTickRate(int tickRatePerSecond)
    {
        ValidateTickRate(tickRatePerSecond);
        Volatile.Write(ref _tickRatePerSecond, tickRatePerSecond);
    }

    private static void ValidateTickRate(int tickRatePerSecond)
    {
        if (tickRatePerSecond < MinTickRatePerSecond || tickRatePerSecond > MaxTickRatePerSecond)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tickRatePerSecond),
                tickRatePerSecond,
                $"Tick rate must be between {MinTickRatePerSecond} and {MaxTickRatePerSecond} ticks per second.");
        }
    }

    public GameTuningOptions GetTuning()
    {
        lock (_simLock)
        {
            return _tuning;
        }
    }

    /// <summary>
    /// Applies updated SQL-backed <see cref="GameTuningOptions"/> live to the running simulation,
    /// immediately rescaling online players' MaxHealth and placed tile/terrain durability caps.
    /// </summary>
    public GameTuningOptions UpdateTuning(GameTuningOptions tuning)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        var sanitized = tuning.Sanitize();

        lock (_simLock)
        {
            var prevPlayerHpMult = _tuning.PlayerHealthMultiplier;
            _tuning = sanitized;
            _worldMap.ApplyHealthTuning(sanitized.WallHealthMultiplier, sanitized.GroundHealth);

            if (MathF.Abs(prevPlayerHpMult - sanitized.PlayerHealthMultiplier) > 0.0001f)
            {
                foreach (var player in _players.Values)
                {
                    var ch = player.Character;
                    var hpRatio = ch.MaxHealth > 0f ? Math.Clamp(ch.Health / ch.MaxHealth, 0f, 1f) : 1f;
                    var nextMax = PlayerStatRules.ResolveMaxHealth(ch, sanitized);
                    ch.MaxHealth = nextMax;
                    ch.Health = player.RespawnSecondsRemaining > 0f
                        ? 0f
                        : MathF.Max(1f, MathF.Round(nextMax * hpRatio, 1));
                    player.IsDirtyForPersistence = true;
                }
            }

            return _tuning;
        }
    }

    public SkillTuningStateSnapshot GetSkillTuningState()
    {
        lock (_simLock)
        {
            return new SkillTuningStateSnapshot(
                Catalog: SkillCatalog.AllDefinitions.Select(SkillTuningStore.ToView).ToArray(),
                Entries: SkillCatalog.AllDefinitions
                    .Select(d => SkillTuningStore.Get(_skillTuning, d.Id))
                    .ToArray());
        }
    }

    public SkillTuningStateSnapshot UpdateSkillTuning(IEnumerable<SkillTuningEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var map = new Dictionary<string, SkillTuningEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in SkillCatalog.AllDefinitions)
        {
            map[def.Id] = new SkillTuningEntry(def.Id).Sanitize();
        }

        foreach (var entry in entries)
        {
            var sanitized = entry.Sanitize();
            if (string.IsNullOrWhiteSpace(sanitized.SkillId) || !map.ContainsKey(sanitized.SkillId))
            {
                continue;
            }

            map[sanitized.SkillId] = sanitized;
        }

        lock (_simLock)
        {
            _skillTuning = map;
            return GetSkillTuningStateUnlocked();
        }
    }

    public void LoadSkillTuningFromConfigs(IReadOnlyDictionary<string, string>? configs)
    {
        lock (_simLock)
        {
            _skillTuning = SkillTuningStore.FromConfigDictionary(configs);
        }
    }

    private SkillTuningStateSnapshot GetSkillTuningStateUnlocked() =>
        new(
            Catalog: SkillCatalog.AllDefinitions.Select(SkillTuningStore.ToView).ToArray(),
            Entries: SkillCatalog.AllDefinitions
                .Select(d => SkillTuningStore.Get(_skillTuning, d.Id))
                .ToArray());

    private void GrantSkillXpLocked(SimulatedPlayer player, string actionKind, float difficultyScale = 1f)
    {
        var levelUps = SkillRules.GrantActionXp(
            player.Character,
            actionKind,
            _tuning,
            _skillTuning,
            difficultyScale);
        foreach (var up in levelUps)
        {
            EnqueueCelebrationLocked(
                player,
                "SkillLevelUp",
                $"{up.SkillName} {up.NewLevel:0}!",
                $"Your {up.SkillName} skill reached level {up.NewLevel:0}.");

            // World-visible float so nearby players see the level-up (same channel as damage pops).
            var ch = player.Character;
            EmitLevelUpFloatLocked(ch.ZoneId, ch.X, ch.Y, ch.Z + 0.85f, up.SkillName, up.NewLevel);
        }

        // Skill level-ups can raise CON-driven MaxHealth — resync without healing past ratio.
        if (levelUps.Count > 0)
        {
            var ch = player.Character;
            var nextMax = PlayerStatRules.ResolveMaxHealth(ch, _tuning);
            if (MathF.Abs(ch.MaxHealth - nextMax) > 0.05f)
            {
                var ratio = ch.MaxHealth > 0f ? Math.Clamp(ch.Health / ch.MaxHealth, 0f, 1f) : 1f;
                ch.MaxHealth = nextMax;
                if (player.RespawnSecondsRemaining <= 0f)
                {
                    ch.Health = MathF.Max(1f, MathF.Round(nextMax * ratio, 1));
                }
            }
        }
    }

    /// <summary>
    /// Character channel strain × Enforcer relief × Channel Toughness skill × global tuning.
    /// </summary>
    private float ResolveChannelStrainMultiplierLocked(SimulatedPlayer player)
    {
        var stats = PlayerStatRules.Resolve(player.Character, _tuning);
        return player.Character.ChannelStrainMultiplier
            * PlayerStatRules.ResolveChannelStrainSkillMultiplier(stats)
            * GetEnforcerStrainMultiplier(player)
            * _tuning.StrainMultiplier;
    }

    private void EmitLevelUpFloatLocked(
        string zoneId,
        float x,
        float y,
        float z,
        string skillName,
        float newLevel)
    {
        if (_damageEvents.Count >= 64)
        {
            _damageEvents.RemoveAt(0);
        }

        _damageEvents.Add(new ActiveDamageEvent(
            EventId: Guid.NewGuid(),
            ZoneId: zoneId,
            Chunk: ChunkCoord.FromPosition(x, y),
            X: MathF.Round(x, 2),
            Y: MathF.Round(y, 2),
            Z: MathF.Round(z, 2),
            Amount: MathF.Round(newLevel, 0),
            Aspect: AuraAspects.Life,
            TargetKind: "LevelUp",
            Tag: string.IsNullOrWhiteSpace(skillName) ? "+lvl" : skillName.Trim(),
            DurationSeconds: 1.45f));
    }

    private void EnqueueCelebrationLocked(
        SimulatedPlayer player,
        string kind,
        string title,
        string message)
    {
        if (player.PendingCelebrations.Count >= 8)
        {
            player.PendingCelebrations.RemoveAt(0);
        }

        player.PendingCelebrations.Add(new CelebrationNotice(kind, title, message));
    }

    private static IReadOnlyList<CelebrationNotice>? DrainCelebrationsLocked(SimulatedPlayer viewer)
    {
        if (viewer.PendingCelebrations.Count == 0)
        {
            return null;
        }

        var batch = viewer.PendingCelebrations.ToArray();
        viewer.PendingCelebrations.Clear();
        return batch;
    }

    public long StepOnce()
    {
        var tick = Interlocked.Increment(ref _currentTick);
        var dt = 1f / TickRatePerSecond;
        var now = DateTime.UtcNow;

        lock (_simLock)
        {
            foreach (var player in _players.Values)
            {
                StepMovement(player, dt, now);
                StepZoneMembership(player, dt);
                StepSacredArtsCore(player, dt, now);
            }

            StepActiveEffects(dt);
            StepFollowingContainersLocked(dt);
            StepCompanionCombatLocked(dt);
            StepExpiringHaulersLocked(now);
            StepNpcsLocked(dt);
            ResolveEntityCollisionsLocked();
            _auraField.StepRegeneration(dt * _tuning.AuraRegenMultiplier);
        }

        return tick;
    }

    public async Task RunAsync(
        CancellationToken cancellationToken,
        Func<long, CancellationToken, Task>? onTickCompleted = null)
    {
        var activeRate = TickRatePerSecond;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / activeRate));

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                var latestRate = TickRatePerSecond;
                if (latestRate != activeRate)
                {
                    activeRate = latestRate;
                    timer.Period = TimeSpan.FromSeconds(1.0 / activeRate);
                }

                var tick = StepOnce();
                if (onTickCompleted is not null)
                {
                    await onTickCompleted(tick, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected during graceful host shutdown.
        }
    }

    public ActiveSession EnterWorld(string connectionId, PlayerCharacter character, bool isAdmin = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentNullException.ThrowIfNull(character);

        var session = new ActiveSession(
            ConnectionId: connectionId,
            CharacterId: character.Id,
            AccountId: character.AccountId,
            CharacterName: character.Name,
            ZoneId: character.ZoneId,
            EnteredAtUtc: DateTime.UtcNow);

        var copy = character.Clone();
        SanitizeCharacterStats(copy);
        SkillCatalog.EnsurePlayerSkills(copy);

        var chunk = ChunkCoord.FromPosition(copy.X, copy.Y); // recomputed after EnsureGlobalPositionLocked

        lock (_simLock)
        {
            RemoveInternal(connectionId, out _, out _);

            string? duplicateConn = null;
            foreach (var pair in _players)
            {
                if (pair.Value.Character.Id == copy.Id)
                {
                    duplicateConn = pair.Key;
                    break;
                }
            }

            if (duplicateConn is not null)
            {
                RemoveInternal(duplicateConn, out _, out _);
            }

            EnsureGlobalPositionLocked(copy);
            chunk = ChunkCoord.FromPosition(copy.X, copy.Y);

            // If a legacy/outdoor character spawns buried inside a rolling hill, settle them cleanly on the hill surface.
            copy.Z = ResolveSupportZGlobalLocked(copy.X, copy.Y, preferredZ: copy.Z);

            SurvivalNeedsRules.EnsureDefaults(copy);

            _players[connectionId] = new SimulatedPlayer(session, copy, chunk)
            {
                IsAdmin = isAdmin
            };
            _spatialGrid.Add(chunk, connectionId);
        }

        return session;
    }

    /// <summary>
    /// Promotes zone-local character XY into global space when the feet still sit inside the zone AABB.
    /// Idempotent for already-global positions outside LocalMin/Max.
    /// </summary>
    private void EnsureGlobalPositionLocked(PlayerCharacter ch)
    {
        if (!_chunkWorld.TryGetPlacement(ch.ZoneId, out var placement))
        {
            return;
        }

        if (placement.ContainsLocal(ch.X, ch.Y))
        {
            ch.X = placement.ToGlobalX(ch.X);
            ch.Y = placement.ToGlobalY(ch.Y);
        }
    }


    private float ResolveSupportZGlobalLocked(float globalX, float globalY, float? preferredZ = null)
    {
        var terrainZ = _worldMap.GetTerrainHeightGlobal(globalX, globalY);
        if (preferredZ is float pref &&
            _worldMap.TryFindSupportZGlobal(globalX, globalY, pref, out var fromPreferred))
        {
            return MathF.Round(fromPreferred, 3);
        }

        if (_worldMap.TryFindSupportZGlobal(globalX, globalY, terrainZ, out var fromTerrain))
        {
            return MathF.Round(fromTerrain, 3);
        }

        // Corridor pads often sit at Z=0 while rolling hills are higher — accept the pad.
        if (_worldMap.TryFindSupportZGlobal(globalX, globalY, 0f, out var fromZero))
        {
            return MathF.Round(fromZero, 3);
        }

        return MathF.Round(terrainZ, 3);
    }

    private (float X, float Y) ToLocalFeetLocked(string zoneId, float globalX, float globalY)
    {
        if (_chunkWorld.TryGetPlacement(zoneId, out var placement))
        {
            return (placement.ToLocalX(globalX), placement.ToLocalY(globalY));
        }

        return (globalX, globalY);
    }


    private (float Range, WorldTile? HitTile, bool HitTerrain, float ImpactX, float ImpactY) TraceRayImpactGlobalLocked(
        string zoneId,
        float globalX,
        float globalY,
        float casterZ,
        float dirX,
        float dirY,
        float maxRange)
    {
        var (lx, ly) = ToLocalFeetLocked(zoneId, globalX, globalY);
        var hit = _worldMap.TraceRayImpact(zoneId, lx, ly, casterZ, dirX, dirY, maxRange);
        if (_chunkWorld.TryGetPlacement(zoneId, out var placement))
        {
            return (
                hit.Range,
                hit.HitTile,
                hit.HitTerrain,
                placement.ToGlobalX(hit.ImpactX),
                placement.ToGlobalY(hit.ImpactY));
        }

        return hit;
    }


    public bool SetPlayerInput(string connectionId, MovementInput input)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        var sanitized = input.Sanitize();
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return false;
            }

            player.Input = sanitized;
            // Keyboard tank-controls can rotate facing without a move vector.
            if (sanitized.HasFacing)
            {
                player.FacingX = sanitized.FacingX;
                player.FacingY = sanitized.FacingY;
            }

            return true;
        }
    }

    public bool SetCoreAction(string connectionId, CoreAction action)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return false;
            }

            if (player.BurnSecondsRemaining > 0f && action != CoreAction.None)
            {
                player.ActiveAction = CoreAction.None;
                return false;
            }

            var activeCore = player.Character.EnsureActiveCore();

            // Cannot Focus/compress when active core's Madra is depleted or negative.
            if (action == CoreAction.Focus && activeCore.MadraCurrent <= 0.05f)
            {
                player.ActiveAction = CoreAction.None;
                return false;
            }

            player.ActiveAction = action;
            return true;
        }
    }

    /// <summary>
    /// Updates the player's live manual circulatory controls (Pressure, Rotate Left/Right, Expand/Contract).
    /// </summary>
    public bool SetCyclingControl(string connectionId, CyclingControlInput input)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return false;
            }

            if (player.BurnSecondsRemaining > 0f)
            {
                player.Circulator.ResetControls();
                player.Weaver.ResetControls();
                return false;
            }

            if (player.Weaver.IsTechniqueMode)
            {
                player.Weaver.SetControl(input);
            }
            else
            {
                player.Circulator.SetControl(input);
            }

            return true;
        }
    }

    /// <summary>
    /// Switches the Character Paper Doll between Cycling mode (false) and Technique Crafting/Weaving mode (true).
    /// </summary>
    public bool SetPaperDollMode(string connectionId, bool techniqueMode)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return false;
            }

            player.Weaver.SetMode(techniqueMode);
            if (techniqueMode)
            {
                player.Circulator.ResetControls();
            }
            else
            {
                player.Weaver.ResetControls();
            }

            return true;
        }
    }

    /// <summary>
    /// Analyzes and loads a player-drawn Paper Doll path into the character's <see cref="TechniqueWeaver"/>.
    /// </summary>
    public TechniquePathAnalysis? SetTechniquePath(
        string connectionId,
        IReadOnlyList<PathPoint> points,
        string? customName = null)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return null;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return null;
            }

            var core = player.Character.EnsureActiveCore();
            var dominant = core.GetDominantAspect();
            var ownedAspects = GetOwnedCoreAspects(core);
            player.PendingCustomTechniqueName = string.IsNullOrWhiteSpace(customName) ? null : customName.Trim();
            player.Weaver.SetMode(true);
            player.Circulator.ResetControls();
            return player.Weaver.SetDrawnPath(points, dominant, player.PendingCustomTechniqueName, ownedAspects);
        }
    }

    /// <summary>
    /// Clears the current drawn technique path on the Paper Doll.
    /// </summary>
    public bool ClearTechniquePath(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return false;
            }

            player.PendingCustomTechniqueName = null;
            player.Weaver.ClearPath();
            return true;
        }
    }

    /// <summary>
    /// Returns starter Sacred Arts pattern blueprints personalized to this character's <see cref="PersonalPathSignature"/>.
    /// </summary>
    public IReadOnlyList<TechniqueBlueprint> GetPersonalizedBlueprints(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return Array.Empty<TechniqueBlueprint>();
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return Array.Empty<TechniqueBlueprint>();
            }

            var core = player.Character.EnsureActiveCore();
            var ownedAspects = GetOwnedCoreAspects(core);
            // Anti-wiki: Path signature techniques only appear after an NPC teacher unlocks them
            // (admins still see full affiliation signature set for tooling).
            IEnumerable<string>? extraIds = DiscoveryArts.ParseIds(player.Character.DiscoveredTechniqueIdsJson);
            if (player.IsAdmin)
            {
                var adminExtras = AffiliationCatalog.ResolveSignatureTechniqueIds(
                    player.Character.ClanId,
                    player.Character.SchoolId)
                    .Concat(extraIds)
                    .Distinct(StringComparer.OrdinalIgnoreCase);
                extraIds = adminExtras;
            }

            return TechniqueCatalog.GetPersonalizedForAspects(
                ownedAspects,
                player.PathSignature,
                extraIds);
        }
    }

    /// <summary>
    /// Triggers a rhythmic Breath pulse in either Cycling mode or Technique Weaving mode.
    /// </summary>
    public CyclingFlowSnapshot? TriggerBreathPulse(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return null;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return null;
            }

            if (player.BurnSecondsRemaining > 0f)
            {
                player.Circulator.ResetControls();
                player.Weaver.ResetControls();
                return player.Circulator.ToSnapshot();
            }

            if (player.Weaver.IsTechniqueMode)
            {
                var auraOk = HasCompatibleRulerAuraLocked(player);
                var (penalty, completed) = player.Weaver.TriggerBreathPulse(auraOk);
                if (penalty > 0f)
                {
                    var strainMult = ResolveChannelStrainMultiplierLocked(player);
                    player.Character.ChannelHeat = MathF.Min(100f, player.Character.ChannelHeat + penalty * strainMult);
                    player.IsDirtyForPersistence = true;
                }

                if (completed)
                {
                    CompleteAndBindWeaveLocked(player, DateTime.UtcNow);
                }

                return player.Circulator.ToSnapshot();
            }

            var cyclePenalty = player.Circulator.TriggerBreathPulse();
            if (cyclePenalty > 0f)
            {
                var strainMult = ResolveChannelStrainMultiplierLocked(player);
                player.Character.ChannelHeat = MathF.Min(100f, player.Character.ChannelHeat + cyclePenalty * strainMult);
                player.IsDirtyForPersistence = true;
            }

            return player.Circulator.ToSnapshot();
        }
    }

    /// <summary>
    /// Flips circulatory CW/CCW in Cycling mode, or reverses drawn-path weave order
    /// (first-made ↔ last-made) in Technique mode.
    /// </summary>
    public CyclingFlowSnapshot? ToggleCyclingDirection(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return null;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return null;
            }

            if (player.BurnSecondsRemaining > 0f)
            {
                player.Circulator.ResetControls();
                player.Weaver.ResetControls();
                return player.Circulator.ToSnapshot();
            }

            if (player.Weaver.IsTechniqueMode)
            {
                var core = player.Character.EnsureActiveCore();
                var ownedAspects = GetOwnedCoreAspects(core);
                player.Weaver.FlipPathOrder(
                    core.GetDominantAspect(),
                    player.PendingCustomTechniqueName,
                    ownedAspects);
            }
            else
            {
                player.Circulator.ToggleFlowDirection();
            }

            return player.Circulator.ToSnapshot();
        }
    }

    /// <summary>
    /// Stops active manual circulatory/weaving controls cleanly (e.g., when closing the Character Window).
    /// </summary>
    public void StopManualCycling(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return;
        }

        lock (_simLock)
        {
            if (_players.TryGetValue(connectionId, out var player))
            {
                player.Circulator.ResetControls();
                player.Weaver.ResetControls();
            }
        }
    }

    /// <summary>
    /// Deletes a saved technique from the character's spirit binding list.
    /// </summary>
    public bool TryDeleteTechnique(
        string connectionId,
        Guid techniqueId,
        out PlayerCharacter? updatedCharacter,
        out string message)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                updatedCharacter = null;
                message = "No active character session.";
                return false;
            }

            var existing = player.Character.Techniques.FirstOrDefault(t => t.Id == techniqueId);
            if (existing is null)
            {
                updatedCharacter = null;
                message = "Technique not found.";
                return false;
            }

            player.Character.Techniques.Remove(existing);
            var sameCoreTechs = player.Character.Techniques
                .Where(t => t.CoreId == existing.CoreId)
                .OrderBy(t => t.SlotIndex)
                .ToList();
            for (var i = 0; i < sameCoreTechs.Count; i++)
            {
                sameCoreTechs[i].SlotIndex = i;
            }

            player.Character.LastSeenAt = DateTime.UtcNow;
            player.IsDirtyForPersistence = true;
            updatedCharacter = player.Character.Clone();
            message = $"Unbound {existing.Name}.";
            return true;
        }
    }

    /// <summary>
    /// Casts one of the character's bound Striker, Enforcer, Forger, or Ruler techniques live in the world!
    /// Ruler techniques strictly require compatible ambient Vital Aura at the player's location.
    /// </summary>
    public bool TryCastTechnique(
        string connectionId,
        Guid techniqueId,
        out string message)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                message = "No active character session.";
                return false;
            }

            if (player.BurnSecondsRemaining > 0f)
            {
                message = "Cannot cast techniques while suffering Channel Burn.";
                return false;
            }

            if (player.StrikerCooldownRemaining > 0f)
            {
                message = "Channels are still recovering from the last technique.";
                return false;
            }

            var ch = player.Character;
            var technique = ch.Techniques.FirstOrDefault(t => t.Id == techniqueId);
            if (technique is null)
            {
                message = "Bound technique not found.";
                return false;
            }

            var core = ch.EnsureActiveCore();
            if (technique.CoreId != Guid.Empty && technique.CoreId != core.Id)
            {
                var ownerCore = ch.Cores.FirstOrDefault(c => c.Id == technique.CoreId);
                var ownerLabel = ownerCore?.Name ?? "another core";
                message = $"Cannot cast {technique.Name}: it is bound to {ownerLabel} — switch cores first!";
                return false;
            }

            var coreMix = CoreAspectMix.Parse(core.AspectCompositionJson);
            var dominantAspect = CoreAspectMix.GetDominantAspect(coreMix);
            var aspectPotency = CoreAspectMix.GetAspectPotency(coreMix);

            // Active core must actually possess this technique's aspect (>= 15% weight) to channel it!
            var requiredAspect = AuraAspects.Normalize(technique.Aspect);
            var hasRequiredAspect = CoreAspectMix.GetWeight(coreMix, requiredAspect) >= 0.15f ||
                                    string.Equals(dominantAspect, requiredAspect, StringComparison.OrdinalIgnoreCase);
            if (!hasRequiredAspect)
            {
                message = $"Cannot cast {technique.Name}: active core ({core.GetAspectSummary()}) lacks {requiredAspect} Madra.";
                return false;
            }

            // Mastery (0..100) reduces cost up to -20% and boosts potency up to +35%!
            // Channeling Power / Mana Manipulation soft scales layer on after mastery (skills small; items/buffs later).
            // MadraDensityRules then maps authored cost → display-bar spend via density × madra pool factor.
            var casterStats = PlayerStatRules.Resolve(ch, _tuning);
            var masteryFrac = Math.Clamp(technique.BindingMastery / 100f, 0f, 1f);
            var masteryCostMul = 1f - 0.20f * masteryFrac;
            var madraCost = MadraDensityRules.ResolveDisplayMadraCost(
                technique.MadraCost,
                core.CoreDensity,
                masteryCostMultiplier: masteryCostMul,
                tuningCostMultiplier: _tuning.SkillMadraCostMultiplier,
                skillCostMultiplier: PlayerStatRules.ResolveMadraCostSkillMultiplier(casterStats));
            var baseStrain = MathF.Max(3f, technique.StrainCost * masteryCostMul);
            var power = technique.PowerMultiplier * (1f + 0.35f * masteryFrac) * aspectPotency *
                PlayerStatRules.ResolveTechniquePowerMultiplier(casterStats);

            if (!MadraDensityRules.MeetsTechniqueDensityGate(
                    technique.TechniqueType,
                    technique.MadraCost,
                    technique.PowerMultiplier,
                    core.CoreDensity,
                    out var densityGateReason))
            {
                message = densityGateReason;
                return false;
            }

            // Ruler techniques MUST find exact matching ambient Vital Aura in the area or they fail!
            if (string.Equals(technique.TechniqueType, TechniqueTypes.Ruler, StringComparison.OrdinalIgnoreCase))
            {
                if (!HasCompatibleRulerAuraLocked(player, requiredAspect))
                {
                    var amb = _auraField.SampleAt(ch.ZoneId, ch.X, ch.Y, GetAuraRelativeZ(ch));
                    var foundLabel = amb.Amount > VitalAuraField.MinUsableAmount && amb.Density >= VitalAuraField.MinVisibleDensity
                        ? (string.IsNullOrWhiteSpace(amb.SecondaryAspect) ? amb.Aspect : $"{amb.Aspect}/{amb.SecondaryAspect}")
                        : "no aura";
                    message = $"Ruler technique {technique.Name} failed: requires {requiredAspect} Vital Aura (area has {foundLabel})!";
                    return false;
                }
            }

            var negativeFloor = -core.MadraMax * core.UnderchargeLimitRatio;
            if (core.MadraCurrent - madraCost < negativeFloor)
            {
                message = $"Active core is too depleted to cast {technique.Name}.";
                return false;
            }

            var dirLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
            var dirX = dirLen > 0.0001f ? player.FacingX / dirLen : 0f;
            var dirY = dirLen > 0.0001f ? player.FacingY / dirLen : 1f;

            var entersDeficit = core.MadraCurrent - madraCost < 0f;
            var strainApplied = (entersDeficit ? MathF.Max(baseStrain * 2.4f, StrikerDeficitStrainCost * 0.85f) : baseStrain)
                * ResolveChannelStrainMultiplierLocked(player);

            core.MadraCurrent = MathF.Max(negativeFloor, core.MadraCurrent - madraCost);
            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + strainApplied);
            ch.LastSeenAt = DateTime.UtcNow;

            var armEnforcerActive = player.ActiveEnforcer is { Target: EnforcerTargets.Arms, RemainingSeconds: > 0f };
            var cooldown = (armEnforcerActive ? StrikerCooldownSeconds * 0.65f : StrikerCooldownSeconds) * _tuning.SkillCooldownMultiplier;
            player.StrikerCooldownRemaining = cooldown;
            player.CoreSwitchStressWindow = CoreSwitchWindowSeconds;
            player.IsDirtyForPersistence = true;

            // Growing binding mastery through real-world use!
            var masteryBefore = technique.BindingMastery;
            technique.BindingMastery = MathF.Min(100f, MathF.Round(technique.BindingMastery + 2.5f, 1));
            if (masteryBefore < 99.95f && technique.BindingMastery >= 99.95f)
            {
                EnqueueCelebrationLocked(
                    player,
                    "TechniqueMastery",
                    $"{technique.Name} Mastered!",
                    $"Your spirit has fully bound {technique.Name}.");
            }

            GrantSkillXpLocked(player, SkillActionKinds.CastTechnique);
            GrantSkillXpLocked(player, SkillActionKinds.ChannelTechnique);

            UpdateSwingFatigueResets(core);

            if (entersDeficit && core.MadraMax < _tuning.MaxCoreCapacityCap)
            {
                var tech = CyclingTechniques.Get(core.ActiveCyclingTechnique);
                var eff = GetFatigueEfficiency(core.UnderchargeFatigue);
                if (eff > 0.001f)
                {
                    core.MadraMax = MathF.Min(
                        _tuning.MaxCoreCapacityCap,
                        core.MadraMax + UnderchargeCastGrowthBurst * eff * core.CoreGrowthMultiplier * tech.CoreGrowthMultiplier * _tuning.MadraCapExpansionMultiplier);
                    core.UnderchargeFatigue = MathF.Min(1f, core.UnderchargeFatigue + UnderchargeCastFatigueBurst * tech.FatigueBuildMultiplier);
                }
            }

            var castAspect = AuraAspects.IsValid(technique.Aspect) ? technique.Aspect : dominantAspect;
            var castAuraDensity = CoreDensityScale.ToDensityRating(core.CoreDensity);

            var rangeScale = MadraDensityRules.ResolveRangeScale(core.CoreDensity);

            if (string.Equals(technique.TechniqueType, TechniqueTypes.Striker, StringComparison.OrdinalIgnoreCase))
            {
                var trait = AuraAspects.GetTrait(castAspect);
                var armBoost = armEnforcerActive ? 1f + player.ActiveEnforcer!.StrikePowerBonus : 1f;
                var rawRange = MathF.Round(trait.StrikerRange * power * armBoost * rangeScale, 2);
                var (range, hitTile, hitTerrain, impactX, impactY) =
                    TraceRayImpactGlobalLocked(ch.ZoneId, ch.X, ch.Y, ch.Z, dirX, dirY, rawRange);

                _activeEffects.Add(new ActiveStrikerEffect(
                    EffectId: Guid.NewGuid(),
                    OwnerCharacterId: ch.Id,
                    ZoneId: ch.ZoneId,
                    Chunk: player.CurrentChunk,
                    Aspect: trait.Name,
                    Style: trait.StrikerStyle,
                    OriginX: ch.X,
                    OriginY: ch.Y,
                    OriginZ: ch.Z,
                    DirX: dirX,
                    DirY: dirY,
                    Range: MathF.Round(range, 2),
                    DurationSeconds: StrikerEffectDurationSeconds));

                if (string.Equals(castAspect, AuraAspects.Life, StringComparison.OrdinalIgnoreCase))
                {
                    var life = TechniqueEffectCatalog.ResolveLifeStrike(power * armBoost);
                    var growth = TechniqueEffectCatalog.ResolveLifeGrowth(power * armBoost);
                    ApplyLifeHealLocked(player, life.HealAmount, life.OverhealFraction);
                    ApplyRayLifeWitherLocked(
                        player,
                        core,
                        life,
                        growth,
                        aspectPotency,
                        dirX,
                        dirY,
                        range,
                        hitTile,
                        hitTerrain,
                        impactX,
                        impactY,
                        DateTime.UtcNow);
                    message = $"Cast Striker: {technique.Name} (Life heal/wither/growth, Mastery {technique.BindingMastery:F0}%).";
                }
                else
                {
                    ApplyRaySkillDamageLocked(
                        player,
                        core,
                        castAspect,
                        baseDamage: 13.72f,
                        powerMultiplier: power * armBoost,
                        aspectPotency: aspectPotency,
                        dirX: dirX,
                        dirY: dirY,
                        clippedRange: range,
                        hitTile: hitTile,
                        hitTerrain: hitTerrain,
                        impactX: impactX,
                        impactY: impactY,
                        now: DateTime.UtcNow);

                    var fieldNote = string.Empty;
                    if (string.Equals(castAspect, AuraAspects.Fire, StringComparison.OrdinalIgnoreCase))
                    {
                        SpawnOrReinforceWorldFieldLocked(
                            WorldFieldKinds.Burn,
                            WorldFieldSources.Technique,
                            AuraAspects.Fire,
                            ch.ZoneId,
                            impactX,
                            impactY,
                            ch.Z,
                            intensity: Math.Clamp(0.85f * power * armBoost, 0.55f, 1.6f),
                            radiusScale: 0.85f + 0.15f * power,
                            durationScale: 0.9f + 0.2f * power,
                            ownerCharacterId: ch.Id);
                        fieldNote = ", lingering burn";
                    }
                    else if (string.Equals(castAspect, AuraAspects.Water, StringComparison.OrdinalIgnoreCase))
                    {
                        var doused = ExtinguishBurnsInRadiusLocked(
                            ch.ZoneId,
                            impactX,
                            impactY,
                            ch.Z,
                            radius: 1.6f + WorldFieldEffectCatalog.WaterTechniqueExtinguishBonusRadius * power);
                        SpawnOrReinforceWorldFieldLocked(
                            WorldFieldKinds.Puddle,
                            WorldFieldSources.Technique,
                            AuraAspects.Water,
                            ch.ZoneId,
                            impactX,
                            impactY,
                            ch.Z,
                            intensity: Math.Clamp(0.90f * power * armBoost, 0.50f, 1.5f),
                            radiusScale: 0.95f + 0.2f * power,
                            durationScale: 1.0f + 0.25f * power,
                            ownerCharacterId: ch.Id);
                        fieldNote = doused > 0
                            ? $", puddle (doused {doused})"
                            : ", puddle";
                    }

                    message = $"Cast Striker: {technique.Name} ({castAspect}{fieldNote}, Mastery {technique.BindingMastery:F0}%).";
                }

                _auraField.ReleaseAura(ch.ZoneId, ch.X + dirX * 3.0f, ch.Y + dirY * 3.0f, castAspect, madraCost * 0.45f, castAuraDensity, GetAuraRelativeZ(ch));
            }
            else if (string.Equals(technique.TechniqueType, TechniqueTypes.Enforcer, StringComparison.OrdinalIgnoreCase))
            {
                var enf = TechniqueEffectCatalog.ResolveEnforcer(castAspect, technique.EnforcerTarget, power);
                var enfDuration = MadraDensityRules.ScaleDurationSeconds(enf.DurationSeconds, core.CoreDensity);
                player.ActiveEnforcer = new ActiveEnforcerState
                {
                    Name = technique.Name,
                    Aspect = castAspect,
                    Target = technique.EnforcerTarget,
                    RemainingSeconds = enfDuration,
                    TotalSeconds = enfDuration,
                    MoveSpeedBonus = enf.MoveSpeedBonus,
                    StrikePowerBonus = enf.StrikePowerBonus,
                    StrainReduction = enf.StrainReduction,
                    DamageMitigation = enf.DamageMitigation,
                    CarryEncumbranceRelief = enf.CarryEncumbranceRelief,
                    HealPerSecond = enf.HealPerSecond,
                    OverhealCapacity = enf.OverhealCapacity
                };

                message = $"Activated Enforcer: {technique.Name} ({technique.EnforcerTarget}, {enfDuration:F0}s).";
            }
            else if (string.Equals(technique.TechniqueType, TechniqueTypes.Forger, StringComparison.OrdinalIgnoreCase))
            {
                if (TechniqueEffectCatalog.IsPhantomHandsForger(castAspect, technique.ForgerShape))
                {
                    var phantomDuration = SpawnPhantomHandsLocked(player, power, core.CoreDensity);
                    _auraField.ReleaseAura(ch.ZoneId, ch.X + dirX * 2.0f, ch.Y + dirY * 2.0f, castAspect, madraCost * 0.30f, castAuraDensity, GetAuraRelativeZ(ch));
                    message = $"Forged Phantom Hands (follow pack, {phantomDuration / 60f:0.#} min).";
                }
                else
                {
                    var duration = MadraDensityRules.ScaleDurationSeconds(
                        technique.ForgerShape == ForgerShapes.Blade ? 16f : 18f,
                        core.CoreDensity);
                    var radius = MadraDensityRules.ScaleRange(
                        technique.ForgerShape == ForgerShapes.Shield ? 1.55f : technique.ForgerShape == ForgerShapes.Orb ? 0.95f : 1.15f,
                        core.CoreDensity);
                    var spawnX = ch.X + dirX * 2.2f;
                    var spawnY = ch.Y + dirY * 2.2f;
                    var spawnZ = ResolveSpellWorldZLocked(ch.ZoneId, spawnX, spawnY, ch.Z);

                    var construct = new ActiveForgedConstruct(
                        ConstructId: Guid.NewGuid(),
                        OwnerCharacterId: ch.Id,
                        ZoneId: ch.ZoneId,
                        Chunk: ChunkCoord.FromPosition(spawnX, spawnY),
                        Name: technique.Name,
                        Aspect: castAspect,
                        Shape: technique.ForgerShape,
                        X: spawnX,
                        Y: spawnY,
                        Z: spawnZ,
                        DirX: dirX,
                        DirY: dirY,
                        Radius: radius,
                        DurationSeconds: duration,
                        CasterCoreDensity: core.CoreDensity,
                        PowerMultiplier: power,
                        AspectPotency: aspectPotency);
                    _forgedConstructs.Add(construct);

                    if (!string.Equals(technique.ForgerShape, ForgerShapes.Shield, StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyAreaSkillDamageLocked(
                            ch.Id,
                            ch.ZoneId,
                            spawnX,
                            spawnY,
                            spawnZ,
                            radius + 0.35f,
                            castAspect,
                            baseDamage: 8.82f,
                            casterCoreDensity: core.CoreDensity,
                            powerMultiplier: power,
                            aspectPotency: aspectPotency,
                            damageTerrain: string.Equals(castAspect, AuraAspects.Earth, StringComparison.OrdinalIgnoreCase) ||
                                           string.Equals(castAspect, AuraAspects.Force, StringComparison.OrdinalIgnoreCase),
                            now: DateTime.UtcNow);
                    }

                    if (TechniqueEffectCatalog.CreatesCondensedStone(castAspect, technique.ForgerShape))
                    {
                        var qty = TechniqueEffectCatalog.CondensedStoneQuantity(technique.ForgerShape, power);
                        InventoryForLocked(player).TryDeposit(ResourceDropRules.CondensedStoneId, qty, spawnX, spawnY, spawnZ);
                    }

                    _auraField.ReleaseAura(ch.ZoneId, spawnX, spawnY, castAspect, madraCost * 0.30f, castAuraDensity, GetAuraRelativeZ(ch));
                    message = $"Forged {technique.Name} ({castAspect} {technique.ForgerShape}).";
                }
            }
            else
            {
            // Ruler: Consume matching ambient Vital Aura and ignite an expanding Ruler Domain!
            var drawn = _auraField.ConsumeAt(ch.ZoneId, ch.X, ch.Y, RulerAuraConsumeAmount, GetAuraRelativeZ(ch));
            var rulerAspect = requiredAspect;
            var zoneRadius = MadraDensityRules.ScaleRange(
                MathF.Round(5.5f + Math.Clamp(drawn.Density, 0.4f, 2.5f) * 1.2f * power, 2),
                core.CoreDensity);
            var isLifeSanctuary = string.Equals(rulerAspect, AuraAspects.Life, StringComparison.OrdinalIgnoreCase);
            var domainZ = ResolveSpellWorldZLocked(ch.ZoneId, ch.X, ch.Y, ch.Z);
            var rulerDuration = MadraDensityRules.ScaleDurationSeconds(
                isLifeSanctuary ? 4.5f : 3.2f,
                core.CoreDensity);

                _rulerZones.Add(new ActiveRulerZone(
                    ZoneEffectId: Guid.NewGuid(),
                    OwnerCharacterId: ch.Id,
                    ZoneId: ch.ZoneId,
                    Chunk: player.CurrentChunk,
                    Name: technique.Name,
                    Aspect: rulerAspect,
                    CenterX: ch.X,
                    CenterY: ch.Y,
                    CenterZ: domainZ,
                    Radius: zoneRadius,
                    DurationSeconds: rulerDuration,
                    CasterCoreDensity: core.CoreDensity,
                    PowerMultiplier: power,
                    AspectPotency: aspectPotency,
                    IsHealingDomain: isLifeSanctuary));

                if (isLifeSanctuary)
                {
                    var growth = TechniqueEffectCatalog.ResolveLifeGrowth(power);
                    ApplyAreaLifeHealLocked(ch.Id, ch.ZoneId, ch.X, ch.Y, domainZ, zoneRadius, healAmount: 14f * power, overhealFraction: 0.35f);
                    ApplyAreaFloraHealLocked(ch.ZoneId, ch.X, ch.Y, domainZ, zoneRadius, growth.AreaFloraHealAmount);
                }
                else
                {
                    ApplyAreaSkillDamageLocked(
                        ch.Id,
                        ch.ZoneId,
                        ch.X,
                        ch.Y,
                        domainZ,
                        zoneRadius,
                        rulerAspect,
                        baseDamage: 11.76f,
                        casterCoreDensity: core.CoreDensity,
                        powerMultiplier: power,
                        aspectPotency: aspectPotency,
                        damageTerrain: true,
                        now: DateTime.UtcNow);
                }

                if (string.Equals(rulerAspect, AuraAspects.Fire, StringComparison.OrdinalIgnoreCase))
                {
                    // Seed several burn patches across the domain (capped by MaxPerZone).
                    SeedWorldFieldsInDiskLocked(
                        WorldFieldKinds.Burn,
                        WorldFieldSources.Technique,
                        AuraAspects.Fire,
                        ch.ZoneId,
                        ch.X,
                        ch.Y,
                        domainZ,
                        zoneRadius * 0.85f,
                        count: Math.Clamp((int)MathF.Round(3f + power * 2f), 3, 7),
                        intensity: Math.Clamp(1.05f * power, 0.7f, 1.8f),
                        ownerCharacterId: ch.Id);
                }
                else if (string.Equals(rulerAspect, AuraAspects.Water, StringComparison.OrdinalIgnoreCase))
                {
                    ExtinguishBurnsInRadiusLocked(ch.ZoneId, ch.X, ch.Y, domainZ, zoneRadius + 0.5f);
                    SeedWorldFieldsInDiskLocked(
                        WorldFieldKinds.Puddle,
                        WorldFieldSources.Technique,
                        AuraAspects.Water,
                        ch.ZoneId,
                        ch.X,
                        ch.Y,
                        domainZ,
                        zoneRadius * 0.90f,
                        count: Math.Clamp((int)MathF.Round(4f + power * 2f), 4, 8),
                        intensity: Math.Clamp(1.0f * power, 0.65f, 1.6f),
                        ownerCharacterId: ch.Id);
                }

                message = $"Commanded Ruler Domain: {technique.Name} ({rulerAspect} Vital Aura, r={zoneRadius:F1}).";
            }

            if (ch.ChannelHeat >= 100f)
            {
                player.BurnSecondsRemaining = _tuning.BurnLockoutSeconds;
                player.ActiveAction = CoreAction.None;
            }

            ch.SyncMirrorsFromActiveCore();
            return true;
        }
    }

    /// <summary>
    /// Switches the player's currently active core. Switching rapidly after using another core
    /// applies adjustable Channel Strain scaled by <see cref="PlayerCharacter.CoreSwitchStrainCost"/>.
    /// </summary>
    public bool TrySelectCore(string connectionId, Guid coreId, out string message)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            message = "Invalid connection.";
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                message = "No active character session.";
                return false;
            }

            var ch = player.Character;
            var current = ch.EnsureActiveCore();
            var target = ch.Cores.FirstOrDefault(c => c.Id == coreId);
            if (target is null)
            {
                message = "Target core not found.";
                return false;
            }

            if (target.Id == current.Id)
            {
                message = $"{target.Name} is already active.";
                return true;
            }

            if (player.BurnSecondsRemaining > 0f)
            {
                message = "Cannot switch cores while suffering Channel Burn.";
                return false;
            }

            // Apply adjustable rapid-switch Channel Strain when switching cores in rapid succession.
            var strainApplied = 0f;
            if (player.CoreSwitchStressWindow > 0f)
            {
                var intensity = Math.Clamp(player.CoreSwitchStressWindow / CoreSwitchWindowSeconds, 0.30f, 1.0f);
                strainApplied = ch.CoreSwitchStrainCost * intensity * ResolveChannelStrainMultiplierLocked(player);
                ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + strainApplied);
            }

            ch.ActiveCoreId = target.Id;
            ch.AttunementAspect = null;
            ch.AttunementProgress = 0f;
            ch.SyncMirrorsFromActiveCore();
            ch.LastSeenAt = DateTime.UtcNow;

            player.Circulator.SelectPreferredPattern(target.ActiveCyclingTechnique);
            player.Weaver.ClearPath();
            player.PendingCustomTechniqueName = null;
            player.CoreSwitchStressWindow = CoreSwitchWindowSeconds;
            player.IsDirtyForPersistence = true;

            if (player.ActiveAction == CoreAction.Focus && target.MadraCurrent <= 0.05f)
            {
                player.ActiveAction = CoreAction.None;
            }

            if (ch.ChannelHeat >= 100f)
            {
                player.BurnSecondsRemaining = _tuning.BurnLockoutSeconds;
                player.ActiveAction = CoreAction.None;
            }

            message = strainApplied > 0.5f
                ? $"Switched to {target.Name} ({target.GetAspectSummary()}) (+{strainApplied:F0}% rapid-switch strain)."
                : $"Switched to {target.Name} ({target.GetAspectSummary()}).";
            return true;
        }
    }

    /// <summary>
    /// Selects the cycling technique (and optional purify target aspect) for the character's currently active core,
    /// immediately syncing the circulatory Breath tempo and Pressure target zone.
    /// Selecting "Focus" tunes the circulatory guide/metronome without overwriting the last-used Cycle technique.
    /// </summary>
    public bool TrySetCyclingTechnique(
        string connectionId,
        string techniqueId,
        string? targetPurifyAspect,
        out string message)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            message = "Invalid connection.";
            return false;
        }

        var isFocusGuide = string.Equals(techniqueId?.Trim(), "Focus", StringComparison.OrdinalIgnoreCase);
        if (!isFocusGuide && !CyclingTechniques.IsValid(techniqueId))
        {
            message = $"Unknown cycling technique '{techniqueId}'.";
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                message = "No active character session.";
                return false;
            }

            var ch = player.Character;
            var core = ch.EnsureActiveCore();

            if (isFocusGuide)
            {
                player.Circulator.SelectPreferredPattern("Focus");
                message = $"Circulatory guide tuned to Core Focus (last cycle remains {CyclingTechniques.Get(core.ActiveCyclingTechnique).DisplayName}).";
                return true;
            }

            var normalized = CyclingTechniques.Normalize(techniqueId);
            var def = CyclingTechniques.Get(normalized);

            if (!player.IsAdmin && !DiscoveryArts.HasCycling(ch, normalized))
            {
                message = $"You have not learned {def.DisplayName} yet — find a Sacred Arts teacher.";
                return false;
            }

            core.ActiveCyclingTechnique = normalized;
            player.Circulator.SelectPreferredPattern(normalized);

            if (!string.IsNullOrWhiteSpace(targetPurifyAspect) && AuraAspects.IsValid(targetPurifyAspect))
            {
                core.TargetPurifyAspect = AuraAspects.Normalize(targetPurifyAspect);
            }
            else if (def.IsPurifier && string.IsNullOrWhiteSpace(core.TargetPurifyAspect))
            {
                core.TargetPurifyAspect = core.GetDominantAspect();
            }

            ch.LastSeenAt = DateTime.UtcNow;
            player.IsDirtyForPersistence = true;

            message = def.IsPurifier
                ? $"{core.Name} cycling set to {def.DisplayName} (Target: {core.TargetPurifyAspect})."
                : $"{core.Name} cycling set to {def.DisplayName}.";
            return true;
        }
    }

    /// <summary>
    /// Sets (or clears, when null/empty) the player's desired target aspect ratio on the active core.
    /// Cycling moves faster toward the configured ratio (1.65x) and resists drifting away from it (0.30x).
    /// </summary>
    public bool TrySetCoreTargetRatio(
        string connectionId,
        IReadOnlyDictionary<string, float>? targetMix,
        out string message)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            message = "Invalid connection.";
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                message = "No active character session.";
                return false;
            }

            var ch = player.Character;
            var core = ch.EnsureActiveCore();

            if (targetMix is null || targetMix.Count == 0)
            {
                core.TargetAspectRatioJson = null;
                ch.LastSeenAt = DateTime.UtcNow;
                player.IsDirtyForPersistence = true;
                message = $"Cleared Path goal for {core.Name}.";
                return true;
            }

            if (!CoreAspectMix.TryValidateTargetMix(targetMix, out var normalizedJson, out var error) ||
                string.IsNullOrWhiteSpace(normalizedJson))
            {
                message = error;
                return false;
            }

            core.TargetAspectRatioJson = normalizedJson;
            ch.LastSeenAt = DateTime.UtcNow;
            player.IsDirtyForPersistence = true;
            message = $"Set {core.Name} Path goal to {core.GetTargetRatioSummary()}.";
            return true;
        }
    }

    /// <summary>
    /// Splits the active core into two independent cores (locked to Foundation or Copper stage).
    /// Retains <see cref="PlayerCharacter.CoreSplitRetentionRatio"/> (default 40%) of MadraMax & MadraCurrent
    /// in each half (20% lost), while preserving full continuous CoreDensity on both halves.
    /// </summary>
    public bool TrySplitActiveCore(
        string connectionId,
        out PlayerCharacter? updatedCharacter,
        out string message)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                updatedCharacter = null;
                message = "No active character session.";
                return false;
            }

            if (player.BurnSecondsRemaining > 0f)
            {
                updatedCharacter = null;
                message = "Cannot split a core while suffering Channel Burn.";
                return false;
            }

            var ch = player.Character;
            if (!CanStageSplitCore(ch.Stage))
            {
                updatedCharacter = null;
                message = $"Core splitting is locked to Foundation and Copper stages (currently {ch.Stage}).";
                return false;
            }

            if (ch.Cores.Count >= MaxCoresPerCharacter)
            {
                updatedCharacter = null;
                message = $"Maximum of {MaxCoresPerCharacter} cores reached.";
                return false;
            }

            var source = ch.EnsureActiveCore();
            if (source.MadraMax < MinMadraMaxToSplit)
            {
                updatedCharacter = null;
                message = $"Active core needs at least {MinMadraMaxToSplit:F0} Max Madra to split (currently {source.MadraMax:F0}).";
                return false;
            }

            var retention = Math.Clamp(ch.CoreSplitRetentionRatio, 0.25f, 0.50f);
            var splitMax = MathF.Max(20f, MathF.Round(source.MadraMax * retention, 1));
            var splitCurrent = MathF.Round(source.MadraCurrent * retention, 1);

            // Original core retains 40% (default) capacity & fullness while preserving full CoreDensity.
            source.MadraMax = splitMax;
            source.MadraCurrent = Math.Clamp(splitCurrent, -splitMax * source.UnderchargeLimitRatio, splitMax * source.OverchargeLimitRatio);
            source.OverchargeFatigue = 0f;
            source.UnderchargeFatigue = 0f;

            var nextIndex = ch.Cores.Count;
            var twinCore = new PlayerCore
            {
                Id = Guid.NewGuid(),
                CharacterId = ch.Id,
                CoreIndex = nextIndex,
                Name = nextIndex == 1 ? "Twin Core" : $"Core {nextIndex + 1}",
                AspectCompositionJson = source.AspectCompositionJson,
                ActiveCyclingTechnique = CyclingTechniques.Balanced,
                TargetPurifyAspect = source.TargetPurifyAspect,
                TargetAspectRatioJson = source.TargetAspectRatioJson,
                MadraCurrent = source.MadraCurrent,
                MadraMax = splitMax,
                CoreDensity = source.CoreDensity, // Density preserved on both halves!
                CoreSwingThreshold = source.CoreSwingThreshold,
                OverchargeLimitRatio = source.OverchargeLimitRatio,
                UnderchargeLimitRatio = source.UnderchargeLimitRatio,
                MadraRegenRate = source.MadraRegenRate,
                CycleEfficiencyMultiplier = source.CycleEfficiencyMultiplier,
                FocusEfficiencyMultiplier = source.FocusEfficiencyMultiplier,
                CoreGrowthMultiplier = source.CoreGrowthMultiplier,
                OverchargeFatigue = 0f,
                UnderchargeFatigue = 0f,
                CreatedAt = DateTime.UtcNow
            };

            ch.Cores.Add(twinCore);
            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + CoreSplitStrainCost * ResolveChannelStrainMultiplierLocked(player));
            ch.LastSeenAt = DateTime.UtcNow;
            ch.SyncMirrorsFromActiveCore();

            player.ActiveAction = CoreAction.None;
            player.CoreSwitchStressWindow = CoreSwitchWindowSeconds;
            player.IsDirtyForPersistence = true;

            if (ch.ChannelHeat >= 100f)
            {
                player.BurnSecondsRemaining = _tuning.BurnLockoutSeconds;
            }

            var retainedPct = MathF.Round(retention * 100f);
            var lostPct = MathF.Round((1f - retention * 2f) * 100f);
            updatedCharacter = ch.Clone();
            message = $"Split {source.Name} into {twinCore.Name}! Both halves kept {retainedPct:F0}% Max Madra ({lostPct:F0}% lost) and full Core Density.";
            return true;
        }
    }

    /// <summary>
    /// Fires the character's placeholder default Striker technique forward in their facing direction.
    /// Allows pushing into negative Madra down to <c>-MadraMax * UnderchargeLimitRatio</c> at heavy
    /// Channel Strain cost while also stretching the core pool (subject to <see cref="PlayerCharacter.UnderchargeFatigue"/>).
    /// </summary>
    public bool TryCastStriker(
        string connectionId,
        out StrikerEffectSnapshot? spawnedEffect,
        out string message)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                spawnedEffect = null;
                message = "No active character session.";
                return false;
            }

            if (player.BurnSecondsRemaining > 0f)
            {
                spawnedEffect = null;
                message = "Cannot cast while suffering Channel Burn.";
                return false;
            }

            if (player.StrikerCooldownRemaining > 0f)
            {
                spawnedEffect = null;
                message = "Striker technique is recharging.";
                return false;
            }

            var ch = player.Character;
            var core = ch.EnsureActiveCore();
            var coreMix = CoreAspectMix.Parse(core.AspectCompositionJson);
            var negativeFloor = -core.MadraMax * core.UnderchargeLimitRatio;
            var strikerCost = MadraDensityRules.ResolveDisplayMadraCost(
                StrikerMadraCost,
                core.CoreDensity,
                masteryCostMultiplier: 1f,
                tuningCostMultiplier: _tuning.SkillMadraCostMultiplier,
                skillCostMultiplier: 1f);
            if (core.MadraCurrent - strikerCost < negativeFloor)
            {
                spawnedEffect = null;
                message = "Active core is too depleted even for a deficit cast.";
                return false;
            }

            var dominantAspect = CoreAspectMix.GetDominantAspect(coreMix);
            var aspectPotency = CoreAspectMix.GetAspectPotency(coreMix);
            var trait = AuraAspects.GetTrait(dominantAspect);
            var dirLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
            var dirX = dirLen > 0.0001f ? player.FacingX / dirLen : 0f;
            var dirY = dirLen > 0.0001f ? player.FacingY / dirLen : 1f;

            var entersOrDeepensDeficit = core.MadraCurrent - strikerCost < 0f;
            var baseStrain = entersOrDeepensDeficit ? StrikerDeficitStrainCost : StrikerBaseStrainCost;

            core.MadraCurrent = MathF.Max(negativeFloor, core.MadraCurrent - strikerCost);
            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + baseStrain * ResolveChannelStrainMultiplierLocked(player));
            ch.LastSeenAt = DateTime.UtcNow;
            player.StrikerCooldownRemaining = StrikerCooldownSeconds * _tuning.SkillCooldownMultiplier;
            player.CoreSwitchStressWindow = CoreSwitchWindowSeconds;
            player.IsDirtyForPersistence = true;

            // Dropping below the core's swing threshold resets Overcharge growth fatigue.
            UpdateSwingFatigueResets(core);

            // Plunging into negative Madra stretches MadraMax (diminished by UnderchargeFatigue).
            if (entersOrDeepensDeficit && core.MadraMax < _tuning.MaxCoreCapacityCap)
            {
                var tech = CyclingTechniques.Get(core.ActiveCyclingTechnique);
                var eff = GetFatigueEfficiency(core.UnderchargeFatigue);
                if (eff > 0.001f)
                {
                    core.MadraMax = MathF.Min(
                        _tuning.MaxCoreCapacityCap,
                        core.MadraMax + UnderchargeCastGrowthBurst * eff * core.CoreGrowthMultiplier * tech.CoreGrowthMultiplier * _tuning.MadraCapExpansionMultiplier);
                    core.UnderchargeFatigue = MathF.Min(1f, core.UnderchargeFatigue + UnderchargeCastFatigueBurst * tech.FatigueBuildMultiplier);
                }
            }

            // Stop Focus immediately if Madra dropped to <= 0.
            if (core.MadraCurrent <= 0.05f && player.ActiveAction == CoreAction.Focus)
            {
                player.ActiveAction = CoreAction.None;
            }

            if (ch.ChannelHeat >= 100f)
            {
                player.BurnSecondsRemaining = _tuning.BurnLockoutSeconds;
                player.ActiveAction = CoreAction.None;
            }

            // Release dissipated Madra into the surrounding area as Vital Aura (strictly less than Madra spent).
            // Mixed cores release proportional aura for their top aspects!
            var castAuraDensity = CoreDensityScale.ToDensityRating(core.CoreDensity);
            var orderedMix = coreMix
                .OrderByDescending(kv => kv.Value)
                .Take(2)
                .ToList();
            var mixTotal = orderedMix.Sum(kv => kv.Value);
            foreach (var (aspect, weight) in orderedMix)
            {
                var share = mixTotal > 0f ? weight / mixTotal : 1f;
                var releaseAmt = StrikerAuraReleaseAmount * share;
                var auraRelZ = GetAuraRelativeZ(ch);
                _auraField.ReleaseAura(ch.ZoneId, ch.X, ch.Y, aspect, releaseAmt * 0.40f, castAuraDensity, auraRelZ);
                _auraField.ReleaseAura(
                    ch.ZoneId,
                    ch.X + dirX * 3.5f,
                    ch.Y + dirY * 3.5f,
                    aspect,
                    releaseAmt * 0.60f,
                    castAuraDensity,
                    auraRelZ);
            }

            ch.SyncMirrorsFromActiveCore();

            var rawStrikerRange = MathF.Round(
                trait.StrikerRange * aspectPotency * MadraDensityRules.ResolveRangeScale(core.CoreDensity),
                2);
            var (clippedRange, hitTile, hitTerrain, impactX, impactY) =
                TraceRayImpactGlobalLocked(ch.ZoneId, ch.X, ch.Y, ch.Z, dirX, dirY, rawStrikerRange);
            var clippedStrikerRange = MathF.Round(clippedRange, 2);

            var effect = new ActiveStrikerEffect(
                EffectId: Guid.NewGuid(),
                OwnerCharacterId: ch.Id,
                ZoneId: ch.ZoneId,
                Chunk: player.CurrentChunk,
                Aspect: trait.Name,
                Style: trait.StrikerStyle,
                OriginX: ch.X,
                OriginY: ch.Y,
                OriginZ: ch.Z,
                DirX: dirX,
                DirY: dirY,
                Range: clippedStrikerRange,
                DurationSeconds: StrikerEffectDurationSeconds);

            _activeEffects.Add(effect);
            ApplyRaySkillDamageLocked(
                player,
                core,
                trait.Name,
                baseDamage: 11.76f,
                powerMultiplier: 1.0f,
                aspectPotency: aspectPotency,
                dirX: dirX,
                dirY: dirY,
                clippedRange: clippedRange,
                hitTile: hitTile,
                hitTerrain: hitTerrain,
                impactX: impactX,
                impactY: impactY,
                now: DateTime.UtcNow);
            spawnedEffect = effect.ToSnapshot();
            var potencyPct = MathF.Round(aspectPotency * 100f);
            message = potencyPct < 99f
                ? $"Cast {trait.StrikerLabel} ({core.GetAspectSummary()}, {potencyPct:F0}% potency)."
                : $"Cast {trait.StrikerLabel} ({core.GetAspectSummary()} {trait.StrikerStyle}).";
            return true;
        }
    }

    public bool TryBreakthrough(string connectionId, out PlayerCharacter? updatedCharacter, out string message)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                updatedCharacter = null;
                message = "No active character session.";
                return false;
            }

            if (!string.Equals(player.Character.Stage, "Foundation", StringComparison.OrdinalIgnoreCase))
            {
                updatedCharacter = null;
                message = $"Breakthrough beyond {player.Character.Stage} is not unlocked yet.";
                return false;
            }

            var ch = player.Character;
            var activeCore = ch.EnsureActiveCore();
            var (_, stageCeiling) = CoreDensityScale.GetStageRange(ch.Stage);
            if (activeCore.CoreDensity < stageCeiling)
            {
                var pct = CoreDensityScale.GetStageProgressPercent(ch.Stage, activeCore.CoreDensity);
                updatedCharacter = null;
                message = $"Core Density must reach 100% ({stageCeiling:F0}) before breaking through (currently {pct:F0}%).";
                return false;
            }

            ch.Stage = "Copper";
            ch.MaxHealth = MathF.Max(ch.MaxHealth, PlayerStatRules.ResolveMaxHealth(ch, _tuning));
            ch.Health = ch.MaxHealth;
            // Keep CoreDensity continuous across stages (Copper starts at the 100 breakpoint).
            activeCore.CoreDensity = MathF.Max(CoreDensityScale.CopperBreakpoint, activeCore.CoreDensity);
            activeCore.MadraMax = MathF.Min(_tuning.MaxCoreCapacityCap, activeCore.MadraMax + 30f);
            activeCore.MadraCurrent = activeCore.MadraMax;
            activeCore.OverchargeFatigue = 0f;
            activeCore.UnderchargeFatigue = 0f;
            ch.ChannelHeat = 0f;
            player.BurnSecondsRemaining = 0f;
            player.ActiveAction = CoreAction.None;
            ch.LastSeenAt = DateTime.UtcNow;
            ch.SyncMirrorsFromActiveCore();
            player.IsDirtyForPersistence = true;
            EnqueueCelebrationLocked(
                player,
                "Breakthrough",
                "Copper!",
                $"{ch.Name} broke through to Copper — Copper Sight awakens.");

            updatedCharacter = ch.Clone();
            message = $"{ch.Name} broke through to Copper! Copper Sight is now active.";
            return true;
        }
    }

    public bool ApplyAdminCultivationUpdate(
        Guid characterId,
        string? stage,
        string? coreAspect,
        float? coreDensity,
        Guid? coreId = null,
        string? secondaryAspect = null,
        float? secondaryWeight = null,
        float? madraCurrent = null,
        float? madraMax = null,
        bool fillMadra = false,
        float? health = null,
        bool fillHealth = false,
        float? channelHeat = null,
        bool clearChannelBurn = false,
        float? x = null,
        float? y = null,
        float? z = null,
        bool activateCore = false)
    {
        lock (_simLock)
        {
            foreach (var player in _players.Values)
            {
                if (player.Character.Id != characterId)
                {
                    continue;
                }

                var ch = player.Character;
                var core = ResolveAdminTargetCoreLocked(ch, coreId);

                if (!string.IsNullOrWhiteSpace(stage))
                {
                    ch.Stage = stage.Trim();
                    ch.MaxHealth = PlayerStatRules.ResolveMaxHealth(ch, _tuning);
                    if (!health.HasValue && !fillHealth)
                    {
                        ch.Health = ch.MaxHealth;
                    }

                    if (!coreDensity.HasValue)
                    {
                        core.CoreDensity = CoreDensityScale.AlignToStage(ch.Stage, core.CoreDensity);
                    }
                }

                ApplyAdminCoreMixLocked(core, coreAspect, secondaryAspect, secondaryWeight, ch);

                if (coreDensity.HasValue)
                {
                    core.CoreDensity = CoreDensityScale.AlignToStage(ch.Stage, coreDensity.Value);
                }

                if (madraMax.HasValue && madraMax.Value > 0f)
                {
                    core.MadraMax = MathF.Round(madraMax.Value, 1);
                }

                if (fillMadra)
                {
                    core.MadraCurrent = core.MadraMax;
                }
                else if (madraCurrent.HasValue)
                {
                    var floor = -core.MadraMax * core.UnderchargeLimitRatio;
                    core.MadraCurrent = Math.Clamp(madraCurrent.Value, floor, core.MadraMax * core.OverchargeLimitRatio);
                }

                if (fillHealth)
                {
                    ch.Health = ch.MaxHealth;
                }
                else if (health.HasValue)
                {
                    ch.Health = Math.Clamp(health.Value, 0f, ch.MaxHealth);
                }

                if (channelHeat.HasValue)
                {
                    ch.ChannelHeat = Math.Clamp(channelHeat.Value, 0f, 100f);
                }

                if (clearChannelBurn)
                {
                    player.BurnSecondsRemaining = 0f;
                }

                if (x.HasValue || y.HasValue || z.HasValue)
                {
                    var nextX = x ?? ch.X;
                    var nextY = y ?? ch.Y;
                    var nextZ = z ?? ch.Z;
                    var (rx, ry, rz) = _worldMap.ResolveMovementGlobal(ch.X, ch.Y, ch.Z, nextX, nextY);
                    ch.X = rx;
                    ch.Y = ry;
                    ch.Z = z.HasValue ? MathF.Round(z.Value, 3) : rz;
                    var newChunk = ChunkCoord.FromPosition(ch.X, ch.Y);
                    if (!newChunk.Equals(player.CurrentChunk))
                    {
                        _spatialGrid.Remove(player.CurrentChunk, player.Session.ConnectionId);
                        player.CurrentChunk = newChunk;
                        _spatialGrid.Add(player.CurrentChunk, player.Session.ConnectionId);
                    }
                }

                if (activateCore && coreId.HasValue && coreId.Value != Guid.Empty)
                {
                    var activate = ch.Cores.FirstOrDefault(c => c.Id == coreId.Value);
                    if (activate is not null)
                    {
                        ch.ActiveCoreId = activate.Id;
                        ch.AttunementAspect = null;
                        ch.AttunementProgress = 0f;
                        player.Circulator.SelectPreferredPattern(activate.ActiveCyclingTechnique);
                        player.Weaver.ClearPath();
                        player.PendingCustomTechniqueName = null;
                    }
                }

                ch.SyncMirrorsFromActiveCore();
                player.IsDirtyForPersistence = true;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Admin-only core split for an in-world character (bypasses burn/Madra gates).
    /// </summary>
    public bool ApplyAdminForceSplitCore(
        Guid characterId,
        out PlayerCharacter? updatedCharacter,
        out string message)
    {
        lock (_simLock)
        {
            foreach (var player in _players.Values)
            {
                if (player.Character.Id != characterId)
                {
                    continue;
                }

                if (!CoreSplitRules.TryForceAdminSplit(player.Character, out _, out message))
                {
                    updatedCharacter = null;
                    return false;
                }

                player.IsDirtyForPersistence = true;
                updatedCharacter = player.Character.Clone();
                return true;
            }
        }

        updatedCharacter = null;
        message = "Character is not currently in-world.";
        return false;
    }

    private static PlayerCore ResolveAdminTargetCoreLocked(PlayerCharacter ch, Guid? coreId)
    {
        if (coreId.HasValue && coreId.Value != Guid.Empty)
        {
            var match = ch.Cores.FirstOrDefault(c => c.Id == coreId.Value);
            if (match is not null)
            {
                return match;
            }
        }

        return ch.EnsureActiveCore();
    }

    private static void ApplyAdminCoreMixLocked(
        PlayerCore core,
        string? coreAspect,
        string? secondaryAspect,
        float? secondaryWeight,
        PlayerCharacter ch)
    {
        if (string.IsNullOrWhiteSpace(coreAspect))
        {
            return;
        }

        if (!AuraAspects.IsValid(coreAspect))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(secondaryAspect) &&
            AuraAspects.IsValid(secondaryAspect) &&
            !string.Equals(coreAspect, secondaryAspect, StringComparison.OrdinalIgnoreCase))
        {
            var secondary = Math.Clamp(secondaryWeight ?? 0.40f, 0.15f, 0.50f);
            var primary = 1f - secondary;
            core.AspectCompositionJson = CoreAspectMix.Serialize(new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Normalize(coreAspect)] = primary,
                [AuraAspects.Normalize(secondaryAspect)] = secondary
            });
        }
        else
        {
            core.AspectCompositionJson = CoreAspectMix.SingleAspectJson(coreAspect);
        }

        ch.AttunementAspect = null;
        ch.AttunementProgress = 0f;
    }

    /// <summary>
    /// Admin tool: spawns or refills a Vital Aura field live inside the authoritative simulation.
    /// </summary>
    public AuraFieldSpawnResult SpawnAdminAuraField(
        string zoneId,
        float x,
        float y,
        string aspect,
        float radius,
        float amountPerCell,
        float density,
        string? secondaryAspect = null,
        float secondaryRatio = 0.40f,
        float z = 0f)
    {
        lock (_simLock)
        {
            return _auraField.SpawnField(
                zoneId,
                x,
                y,
                aspect,
                radius,
                amountPerCell,
                density,
                secondaryAspect,
                secondaryRatio,
                z);
        }
    }

    /// <summary>
    /// Reads the live Vital Aura cell state at (x, y, z) in a thread-safe manner.
    /// </summary>
    public AuraSample SampleAuraAt(string zoneId, float x, float y, float z = 0f)
    {
        lock (_simLock)
        {
            return _auraField.SampleAt(zoneId, x, y, z);
        }
    }

    public bool LeaveWorld(string connectionId, out ActiveSession? removedSession) =>
        LeaveWorld(connectionId, out removedSession, out _);

    public bool LeaveWorld(
        string connectionId,
        out ActiveSession? removedSession,
        out PlayerCharacter? latestCharacter)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            removedSession = null;
            latestCharacter = null;
            return false;
        }

        lock (_simLock)
        {
            return RemoveInternal(connectionId, out removedSession, out latestCharacter);
        }
    }

    /// <summary>
    /// Travels the live player to a connected Sacred Valley zone (or any known zone when <paramref name="requireConnection"/> is false).
    /// Updates <see cref="PlayerCharacter.ZoneId"/>, spatial index, and session.
    /// Default spawn is (0,0); corridor handoffs pass arrival coords on the destination road.
    /// </summary>
    public bool TryTravelToZone(
        string connectionId,
        string targetZoneId,
        out string message,
        bool requireConnection = true,
        float? arriveX = null,
        float? arriveY = null)
    {
        message = "Not in world.";
        if (string.IsNullOrWhiteSpace(connectionId) || string.IsNullOrWhiteSpace(targetZoneId))
        {
            message = "Connection and target zone are required.";
            return false;
        }

        var target = targetZoneId.Trim();
        if (!SacredValleyZoneCatalog.IsKnown(target))
        {
            message = $"Unknown Sacred Valley zone '{target}'.";
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                message = "Not in world.";
                return false;
            }

            var ch = player.Character;
            if (string.Equals(ch.ZoneId, target, StringComparison.OrdinalIgnoreCase))
            {
                message = $"Already in {target}.";
                return false;
            }

            if (requireConnection && !SacredValleyZoneCatalog.AreConnected(ch.ZoneId, target))
            {
                var fromName = SacredValleyZoneCatalog.Get(ch.ZoneId)?.DisplayName ?? ch.ZoneId;
                var toName = SacredValleyZoneCatalog.Get(target)?.DisplayName ?? target;
                message = $"{fromName} does not connect directly to {toName}.";
                return false;
            }

            ApplyZoneTransferLocked(
                player,
                SacredValleyZoneCatalog.Get(target)!.ZoneId,
                arriveX ?? 0f,
                arriveY ?? 0f);

            var label = SacredValleyZoneCatalog.Get(ch.ZoneId)?.DisplayName ?? ch.ZoneId;
            message = $"Traveled to {label}.";
            return true;
        }
    }

    /// <summary>
    /// Hub / admin travel: arrive coords are zone-local and composed to global. Always hard-refreshes geometry.
    /// </summary>
    private void ApplyZoneTransferLocked(
        SimulatedPlayer player,
        string targetZoneId,
        float arriveLocalX,
        float arriveLocalY)
    {
        var ch = player.Character;
        var connectionId = player.Session.ConnectionId;
        _spatialGrid.Remove(player.CurrentChunk, connectionId);

        ch.ZoneId = targetZoneId;
        if (_chunkWorld.TryGetPlacement(targetZoneId, out var placement))
        {
            ch.X = placement.ToGlobalX(arriveLocalX);
            ch.Y = placement.ToGlobalY(arriveLocalY);
        }
        else
        {
            ch.X = arriveLocalX;
            ch.Y = arriveLocalY;
        }

        ch.Z = ResolveSupportZGlobalLocked(ch.X, ch.Y);
        player.CurrentChunk = ChunkCoord.FromPosition(ch.X, ch.Y);
        _spatialGrid.Add(player.CurrentChunk, connectionId);
        player.Session = player.Session with { ZoneId = ch.ZoneId, X = ch.X, Y = ch.Y };
        player.IsDirtyForPersistence = true;
        player.PendingTileChunks.Clear();
        player.LastSeamHandoffKey = null;
        player.SoftSeamTransferPending = false;
        // Hub / admin travel — force a full tile stream replace on the next snapshot.
        player.LastStaticGeometryZoneId = null;
        player.ZoneMembershipCooldownRemaining = 0.35f;
    }

    public bool TryGetSession(string connectionId, out ActiveSession? session)
    {
        lock (_simLock)
        {
            if (_players.TryGetValue(connectionId, out var player))
            {
                session = player.Session;
                return true;
            }
        }

        session = null;
        return false;
    }

    public bool TryGetCharacterState(string connectionId, out PlayerCharacter? character)
    {
        lock (_simLock)
        {
            if (_players.TryGetValue(connectionId, out var player))
            {
                character = player.Character.Clone();
                return true;
            }
        }

        character = null;
        return false;
    }

    public IReadOnlyList<ActiveSession> RemoveSessionsForCharacter(Guid characterId)
    {
        var removed = new List<ActiveSession>();
        lock (_simLock)
        {
            var matching = _players
                .Where(p => p.Value.Character.Id == characterId)
                .Select(p => p.Key)
                .ToArray();

            foreach (var connId in matching)
            {
                if (RemoveInternal(connId, out var session, out _) && session is not null)
                {
                    removed.Add(session);
                }
            }
        }

        return removed;
    }

    public IReadOnlyList<ActiveSession> RemoveSessionsForAccount(Guid accountId)
    {
        var removed = new List<ActiveSession>();
        lock (_simLock)
        {
            var matching = _players
                .Where(p => p.Value.Character.AccountId == accountId)
                .Select(p => p.Key)
                .ToArray();

            foreach (var connId in matching)
            {
                if (RemoveInternal(connId, out var session, out _) && session is not null)
                {
                    removed.Add(session);
                }
            }
        }

        return removed;
    }

    public IReadOnlyCollection<ActiveSession> GetActiveSessions()
    {
        lock (_simLock)
        {
            return _players.Values
                .Select(p => p.Session with
                {
                    X = MathF.Round(p.Character.X, 2),
                    Y = MathF.Round(p.Character.Y, 2)
                })
                .ToArray();
        }
    }

    public WorldStateSnapshot? BuildWorldSnapshotForConnection(string connectionId)
    {
        var tick = CurrentTick;
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var viewer))
            {
                return null;
            }

            // Hub/action replies always include static geometry so build/break/sculpt feel immediate.
            var snap = BuildSnapshotLocked(viewer, tick, forceStaticGeometry: true, netSendStride: 1);
            viewer.LastNetSendTick = tick;
            return snap;
        }
    }

    public IReadOnlyList<(string ConnectionId, WorldStateSnapshot Snapshot)> BuildWorldSnapshotsForAllPlayers()
    {
        var tick = CurrentTick;
        lock (_simLock)
        {
            if (_players.Count == 0)
            {
                return Array.Empty<(string, WorldStateSnapshot)>();
            }

            var results = new List<(string, WorldStateSnapshot)>(_players.Count);
            var tickRate = TickRatePerSecond;
            foreach (var player in _players.Values)
            {
                var hasPendingTiles = player.PendingTileChunks.Count > 0;
                var idle = IsNetIdleLocked(player);
                var stride = ResolveNetSendStride(tickRate, idle, player.NetQuality);
                var dueForHotState = player.LastNetSendTick <= 0 || tick - player.LastNetSendTick >= stride;
                var dripInterval = ClientNetQualityBudgets.TileDripIntervalTicks(player.NetQuality, tickRate);
                var dueForTileDrip = hasPendingTiles
                    && (player.LastTileDripTick <= 0 || tick - player.LastTileDripTick >= dripInterval);

                // Hot and tile drips are independent messages: hot stays lean (no tile bytes),
                // drips carry stream slices. Both may fire on the same sim tick.
                if (!dueForHotState && !dueForTileDrip)
                {
                    continue;
                }

                if (dueForHotState)
                {
                    var hot = BuildSnapshotLocked(player, tick, forceStaticGeometry: false, netSendStride: stride);
                    player.LastNetSendTick = tick;
                    results.Add((player.Session.ConnectionId, hot));
                }

                if (dueForTileDrip && player.PendingTileChunks.Count > 0)
                {
                    var drip = BuildTileDripSnapshotLocked(player, tick);
                    player.LastTileDripTick = tick;
                    results.Add((player.Session.ConnectionId, drip));
                }
            }

            return results;
        }
    }

    private static bool IsNetIdleLocked(SimulatedPlayer player) =>
        player.Input.IsZero
        && player.ActiveAction == CoreAction.None
        && player.BurnSecondsRemaining <= 0f
        && player.SecondsSinceDamaged >= 1.25f
        && player.PendingAction is null
        && player.StrikerCooldownRemaining <= 0f
        && player.ActiveEnforcer is null;

    public IReadOnlyList<PlayerCharacter> DrainDirtyCharacters()
    {
        lock (_simLock)
        {
            var dirty = new List<PlayerCharacter>();
            foreach (var player in _players.Values)
            {
                if (player.IsDirtyForPersistence)
                {
                    dirty.Add(player.Character.Clone());
                    player.IsDirtyForPersistence = false;
                }
            }

            return dirty;
        }
    }

    /// <summary>Default/high preset active send rate (see <see cref="ClientNetQualityBudgets"/>).</summary>
    public const int ActiveWorldStateSendHz = 10;

    /// <summary>Default/high preset idle send rate.</summary>
    public const int IdleWorldStateSendHz = 5;

    /// <summary>
    /// Legacy high-end tile cap used by tests; live sends use per-player <see cref="ClientNetQualityBudgets.MaxTilesPerMessage"/>.
    /// </summary>
    public const int MaxWorldTilesPerMessage = 48;

    /// <summary>
    /// Minimum seconds between passive geometry restreams (non-force bumps). Flora health no longer bumps
    /// version; this is a backstop for rare promote/other soft changes so standstill can go quiet.
    /// </summary>
    public const int MinPassiveGeometryRestreamSeconds = 30;

    /// <summary>Test/admin visibility into the broadcast geometry generation counter.</summary>
    public long WorldGeometryVersion
    {
        get
        {
            lock (_simLock)
            {
                return _worldGeometryVersion;
            }
        }
    }

    public ServerStatusSnapshot CreateStatusSnapshot(bool databaseConnected) =>
        new(
            CurrentTick: CurrentTick,
            TickRate: TickRatePerSecond,
            ActivePlayerCount: ActivePlayerCount,
            ServerUptimeSeconds: Math.Round(UptimeSeconds, 1),
            DatabaseConnected: databaseConnected,
            WorldStateSendHz: ActiveWorldStateSendHz);

    public static int ResolveNetSendStride(
        int tickRatePerSecond,
        bool idle,
        ClientNetQuality quality = ClientNetQuality.High)
    {
        var targetHz = idle
            ? ClientNetQualityBudgets.IdleSendHz(quality)
            : ClientNetQualityBudgets.ActiveSendHz(quality);
        return Math.Max(1, (int)Math.Round(tickRatePerSecond / (double)targetHz));
    }

    /// <summary>Applies the client's High/Mid/Low world-state budget preference.</summary>
    public ClientNetQuality SetNetQuality(string connectionId, string? quality)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        var parsed = ClientNetQualityBudgets.Parse(quality);
        lock (_simLock)
        {
            if (_players.TryGetValue(connectionId, out var player))
            {
                player.NetQuality = parsed;
            }
        }

        return parsed;
    }

    public ClientNetQuality GetNetQuality(string connectionId)
    {
        lock (_simLock)
        {
            return _players.TryGetValue(connectionId, out var player)
                ? player.NetQuality
                : ClientNetQuality.Mid;
        }
    }

    private void StepMovement(SimulatedPlayer player, float dt, DateTime now)
    {
        if (player.Input.HasFacing)
        {
            player.FacingX = player.Input.FacingX;
            player.FacingY = player.Input.FacingY;
        }

        if (player.Input.IsZero)
        {
            return;
        }

        var ruleSet = _stageRules.Resolve(player.Character.Stage);
        var speedMultiplier = player.ActiveAction == CoreAction.None ? 1f : 0.45f;
        if (player.ActiveEnforcer is { RemainingSeconds: > 0f } enforcer)
        {
            speedMultiplier *= 1f + enforcer.MoveSpeedBonus;
        }

        if (player.WitherRemainingSeconds > 0f)
        {
            speedMultiplier *= Math.Clamp(1f - player.WitherMovePenalty, 0.45f, 1f);
        }

        var puddleSlow = GetWorldFieldMovePenaltyLocked(player);
        if (puddleSlow > 0.01f)
        {
            speedMultiplier *= Math.Clamp(1f - puddleSlow, 0.40f, 1f);
        }

        var quicknessMult = PlayerStatRules.ResolveMoveSpeedMultiplier(PlayerStatRules.Resolve(player.Character, _tuning));
        var needsMult = SurvivalNeedsRules.ResolveMoveSpeedMultiplier(player.Character);
        var speed = ruleSet.BaseMoveSpeed * speedMultiplier * _tuning.MoveSpeedMultiplier * quicknessMult * needsMult *
                    GetHandsEncumbranceMultiplierLocked(player.Character.Id);

        var targetX = player.Character.X + player.Input.MoveX * speed * dt;
        var targetY = player.Character.Y + player.Input.MoveY * speed * dt;
        var (resolvedX, resolvedY, resolvedZ) = _worldMap.ResolveMovementGlobal(
            player.Character.X,
            player.Character.Y,
            player.Character.Z,
            targetX,
            targetY);

        player.Character.X = resolvedX;
        player.Character.Y = resolvedY;
        player.Character.Z = resolvedZ;
        player.Character.LastSeenAt = now;

        // Joystick / world-relative move: face along travel. Keyboard tank-controls already set facing.
        if (!player.Input.HasFacing)
        {
            var inputLen = MathF.Sqrt(
                player.Input.MoveX * player.Input.MoveX +
                player.Input.MoveY * player.Input.MoveY);
            if (inputLen > 0.0001f)
            {
                player.FacingX = player.Input.MoveX / inputLen;
                player.FacingY = player.Input.MoveY / inputLen;
            }
        }

        var nextChunk = ChunkCoord.FromPosition(player.Character.X, player.Character.Y);
        if (nextChunk != player.CurrentChunk)
        {
            _spatialGrid.Move(
                player.CurrentChunk,
                nextChunk,
                player.Session.ConnectionId);
            player.CurrentChunk = nextChunk;
        }

        player.IsDirtyForPersistence = true;
    }

    /// <summary>
    /// Silent ZoneId membership update when feet cross an abutting edge — no XY rewrite.
    /// </summary>
    private void StepZoneMembership(SimulatedPlayer player, float dt)
    {
        if (player.ZoneMembershipCooldownRemaining > 0f)
        {
            player.ZoneMembershipCooldownRemaining = Math.Max(0f, player.ZoneMembershipCooldownRemaining - dt);
            return;
        }

        if (player.RespawnSecondsRemaining > 0.05f)
        {
            return;
        }

        var ch = player.Character;
        var resolved = _chunkWorld.ResolveZone(ch.X, ch.Y);
        if (resolved is null ||
            string.Equals(resolved, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!_chunkWorld.AllowsSilentMembership(ch.ZoneId, resolved))
        {
            return;
        }

        ApplySilentZoneMembershipLocked(player, resolved);
    }

    private void ApplySilentZoneMembershipLocked(SimulatedPlayer player, string targetZoneId)
    {
        var ch = player.Character;
        ch.ZoneId = targetZoneId;
        player.Session = player.Session with { ZoneId = ch.ZoneId };
        player.IsDirtyForPersistence = true;
        player.SoftSeamTransferPending = false;
        player.LastSeamHandoffKey = null;
        player.ZoneMembershipCooldownRemaining = 0.35f;
        // Zone membership alone must not force a TileStream replace.
    }

    /// <summary>
    /// Soft bumper-car pass: push overlapping players, NPCs, and mobile animals/carts apart,
    /// then re-snap against world collision so bumps never tunnel through walls.
    /// </summary>
    private void ResolveEntityCollisionsLocked()
    {
        // Body list: (kind, id, x, y, z, radius, mass) — kind 0=player conn, 1=npc, 2=container
        var bodies = new List<(int Kind, string Id, float X, float Y, float Z, float Radius, float Mass)>(
            _players.Count + _npcs.Count + 8);

        foreach (var (connId, player) in _players)
        {
            if (player.RespawnSecondsRemaining > 0.05f)
            {
                continue;
            }

            var ch = player.Character;
            bodies.Add((
                0,
                connId,
                ch.X,
                ch.Y,
                ch.Z,
                EntitySeparationRules.PlayerRadius,
                EntitySeparationRules.PlayerMass));
        }

        foreach (var npc in _npcs.Values)
        {
            if (npc.RespawnSecondsRemaining > 0.05f || npc.Health <= 0.05f)
            {
                continue;
            }

            bodies.Add((
                1,
                npc.Id.ToString("N"),
                npc.X,
                npc.Y,
                npc.Z,
                EntitySeparationRules.NpcRadius,
                EntitySeparationRules.NpcMass));
        }

        foreach (var container in _worldContainers.Values)
        {
            if (string.IsNullOrWhiteSpace(container.ZoneId) ||
                !ContainerTypes.IsMobileWorldContainer(container.ContainerType))
            {
                continue;
            }

            bodies.Add((
                2,
                container.Id.ToString("N"),
                container.X,
                container.Y,
                container.Z,
                EntitySeparationRules.RadiusForMobileContainer(container.ContainerType),
                EntitySeparationRules.MassForMobileContainer(container.ContainerType)));
        }

        if (bodies.Count < 2)
        {
            return;
        }

        // Two soft passes catch multi-body piles without hard jitter.
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < bodies.Count; i++)
            {
                for (var j = i + 1; j < bodies.Count; j++)
                {
                    var a = bodies[i];
                    var b = bodies[j];
                    if (MathF.Abs(a.Z - b.Z) > EntitySeparationRules.ZTolerance)
                    {
                        continue;
                    }

                    // Same-zone only (players/npcs/containers carry zone via lookup below).
                    if (!BodiesShareZoneLocked(a.Kind, a.Id, b.Kind, b.Id))
                    {
                        continue;
                    }

                    var ax = a.X;
                    var ay = a.Y;
                    var bx = b.X;
                    var by = b.Y;
                    if (!EntitySeparationRules.TrySeparate(
                            ref ax,
                            ref ay,
                            a.Radius,
                            a.Mass,
                            ref bx,
                            ref by,
                            b.Radius,
                            b.Mass))
                    {
                        continue;
                    }

                    ApplySeparatedPositionLocked(a.Kind, a.Id, ax, ay, a.Z);
                    ApplySeparatedPositionLocked(b.Kind, b.Id, bx, by, b.Z);
                    bodies[i] = a with { X = ax, Y = ay };
                    bodies[j] = b with { X = bx, Y = by };
                }
            }
        }
    }

    private bool BodiesShareZoneLocked(int kindA, string idA, int kindB, string idB)
    {
        var zoneA = ResolveBodyZoneLocked(kindA, idA);
        var zoneB = ResolveBodyZoneLocked(kindB, idB);
        return !string.IsNullOrWhiteSpace(zoneA) &&
               string.Equals(zoneA, zoneB, StringComparison.OrdinalIgnoreCase);
    }

    private string? ResolveBodyZoneLocked(int kind, string id) =>
        kind switch
        {
            0 when _players.TryGetValue(id, out var player) => player.Character.ZoneId,
            1 when Guid.TryParse(id, out var npcId) && _npcs.TryGetValue(npcId, out var npc) => npc.ZoneId,
            2 when Guid.TryParse(id, out var containerId) && _worldContainers.TryGetValue(containerId, out var c) => c.ZoneId,
            _ => null
        };

    private void ApplySeparatedPositionLocked(int kind, string id, float x, float y, float z)
    {
        switch (kind)
        {
            case 0:
            {
                if (!_players.TryGetValue(id, out var player))
                {
                    return;
                }

                var ch = player.Character;
                var (rx, ry, rz) = _worldMap.ResolveMovementGlobal(ch.X, ch.Y, ch.Z, x, y);
                if (MathF.Abs(rx - ch.X) < 0.0005f && MathF.Abs(ry - ch.Y) < 0.0005f)
                {
                    return;
                }

                ch.X = rx;
                ch.Y = ry;
                ch.Z = rz;
                var nextChunk = ChunkCoord.FromPosition(ch.X, ch.Y);
                if (nextChunk != player.CurrentChunk)
                {
                    _spatialGrid.Move(player.CurrentChunk, nextChunk, player.Session.ConnectionId);
                    player.CurrentChunk = nextChunk;
                }

                player.IsDirtyForPersistence = true;
                break;
            }
            case 1:
            {
                if (!Guid.TryParse(id, out var npcId) || !_npcs.TryGetValue(npcId, out var npc))
                {
                    return;
                }

                var (rx, ry, rz) = _worldMap.ResolveMovementGlobal(npc.X, npc.Y, npc.Z, x, y);
                npc.X = rx;
                npc.Y = ry;
                npc.Z = rz;
                break;
            }
            case 2:
            {
                if (!Guid.TryParse(id, out var containerId) || !_worldContainers.TryGetValue(containerId, out var container) ||
                    string.IsNullOrWhiteSpace(container.ZoneId))
                {
                    return;
                }

                var (rx, ry, rz) = _worldMap.ResolveMovementGlobal(
                    container.X,
                    container.Y,
                    container.Z,
                    x,
                    y);
                if (MathF.Abs(rx - container.X) < 0.0005f && MathF.Abs(ry - container.Y) < 0.0005f)
                {
                    return;
                }

                container.X = MathF.Round(rx, 3);
                container.Y = MathF.Round(ry, 3);
                container.Z = MathF.Round(rz, 3);
                container.UpdatedAt = DateTime.UtcNow;
                _dirtyContainerIds.Add(container.Id);
                break;
            }
        }
    }

    /// <summary>
    /// Manual-cycle technique id: prefer the player's selected technique when spinning its
    /// preferred direction so Refining Filter cannot steal Ravenous (outer CCW orbit).
    /// </summary>
    private static string ResolveManualCyclingTechniqueId(SimulatedPlayer player)
    {
        var detected = player.Circulator.DetectedPattern;
        if (string.Equals(detected, "Focus", StringComparison.OrdinalIgnoreCase))
        {
            return detected;
        }

        var preferred = player.Circulator.PreferredPattern;
        if (!IsStickyPreferredTechnique(preferred))
        {
            return detected;
        }

        var preferredDir = CyclingCirculator.GetPreferredFlowDirection(preferred);
        if (Math.Sign(player.Circulator.FlowDirection) == preferredDir &&
            CyclingTechniques.IsValid(preferred))
        {
            return CyclingTechniques.Normalize(preferred);
        }

        return detected;
    }

    private static bool IsStickyPreferredTechnique(string? preferred) =>
        !string.IsNullOrWhiteSpace(preferred) &&
        !string.Equals(preferred, CyclingTechniques.Balanced, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(preferred, "Focus", StringComparison.OrdinalIgnoreCase);

    private void StepSacredArtsCore(SimulatedPlayer player, float dt, DateTime now)
    {
        var ch = player.Character;
        var core = ch.EnsureActiveCore();

        if (player.StrikerCooldownRemaining > 0f)
        {
            player.StrikerCooldownRemaining = MathF.Max(0f, player.StrikerCooldownRemaining - dt);
        }

        if (player.ItemActionCooldownRemaining > 0f)
        {
            player.ItemActionCooldownRemaining = MathF.Max(0f, player.ItemActionCooldownRemaining - dt);
        }

        StepPendingWorldActionLocked(player, dt);

        if (player.CoreSwitchStressWindow > 0f)
        {
            player.CoreSwitchStressWindow = MathF.Max(0f, player.CoreSwitchStressWindow - dt);
        }

        if (player.ActiveEnforcer is not null)
        {
            player.ActiveEnforcer.RemainingSeconds = MathF.Max(0f, player.ActiveEnforcer.RemainingSeconds - dt);
            if (player.ActiveEnforcer.HealPerSecond > 0.01f && player.RespawnSecondsRemaining <= 0f)
            {
                ApplyLifeHealLocked(
                    player,
                    player.ActiveEnforcer.HealPerSecond * dt,
                    overhealFraction: 0.40f,
                    overhealCapOverride: player.ActiveEnforcer.OverhealCapacity);
            }

            if (player.ActiveEnforcer.RemainingSeconds <= 0f)
            {
                player.ActiveEnforcer = null;
            }
        }

        if (player.WitherRemainingSeconds > 0f)
        {
            player.WitherRemainingSeconds = MathF.Max(0f, player.WitherRemainingSeconds - dt);
            if (player.WitherRemainingSeconds <= 0f)
            {
                player.WitherMovePenalty = 0f;
                player.WitherDamageTakenAmp = 0f;
            }
        }

        if (player.VitalOverflow > 0f)
        {
            // Overflow bleeds off; while present it makes the body fragile (see ApplyDamageToPlayerLocked).
            player.VitalOverflow = MathF.Max(0f, player.VitalOverflow - 3.5f * dt);
        }

        var (loopCompleted, turbulenceStrain) = player.Circulator.Step(dt);

        var ambient = _auraField.SampleAt(ch.ZoneId, ch.X, ch.Y, GetAuraRelativeZ(ch));
        player.LastAmbientAspect = ambient.Aspect;
        player.LastAmbientSecondaryAspect = ambient.SecondaryAspect;
        player.LastAmbientDensity = ambient.Density;
        player.LastAmbientAmount = ambient.Amount;

        // Step Technique Weaver when the player is in Paper Doll Techniques mode!
        if (player.Weaver.IsTechniqueMode && player.BurnSecondsRemaining <= 0f)
        {
            var rulerAuraOk = HasCompatibleRulerAuraLocked(player);
            var (weaveStrain, weaveMadra, completedWeave) = player.Weaver.Step(dt, rulerAuraOk, core.MadraCurrent);
            if (weaveMadra > 0f)
            {
                core.MadraCurrent = MathF.Max(0f, core.MadraCurrent - weaveMadra);
                player.IsDirtyForPersistence = true;
            }

            if (weaveStrain > 0f)
            {
                ch.ChannelHeat = MathF.Min(
                    100f,
                    ch.ChannelHeat + weaveStrain * ResolveChannelStrainMultiplierLocked(player));
                player.IsDirtyForPersistence = true;
            }

            if (completedWeave)
            {
                CompleteAndBindWeaveLocked(player, now);
            }
        }

        var hasUsableAura =
            ambient.Amount > VitalAuraField.MinUsableAmount &&
            ambient.Density >= VitalAuraField.MinVisibleDensity;

        var coreMix = CoreAspectMix.Parse(core.AspectCompositionJson);
        Dictionary<string, float>? targetMix = string.IsNullOrWhiteSpace(core.TargetAspectRatioJson)
            ? null
            : CoreAspectMix.Parse(core.TargetAspectRatioJson);

        var isManualFlow = player.Circulator.IsManualActive && player.Circulator.FlowQuality >= 0.12f;
        var isManualFocus = isManualFlow && string.Equals(player.Circulator.DetectedPattern, "Focus", StringComparison.OrdinalIgnoreCase);
        var isManualCycle = isManualFlow && !isManualFocus;
        var effectiveAction = isManualFocus
            ? CoreAction.Focus
            : isManualCycle
                ? CoreAction.Cycle
                : player.ActiveAction;

        // Manual cycling technique identity: sticky selected technique while spun its preferred way
        // (Ravenous CCW must not become Refining Filter just because the orbit is outer).
        // Free discovery (DetectedPattern) only for Balanced free-play or against-preferred spin.
        var activeTechniqueId = isManualCycle
            ? ResolveManualCyclingTechniqueId(player)
            : core.ActiveCyclingTechnique;
        if (isManualCycle && CyclingTechniques.IsValid(activeTechniqueId))
        {
            var normalizedManual = CyclingTechniques.Normalize(activeTechniqueId);
            if (!string.Equals(core.ActiveCyclingTechnique, normalizedManual, StringComparison.OrdinalIgnoreCase))
            {
                core.ActiveCyclingTechnique = normalizedManual;
                // Do not SyncPreferredPattern from free-discovery here when sticky preferred already set —
                // Sync only when discovery actually changed the selected technique identity.
                if (!IsStickyPreferredTechnique(player.Circulator.PreferredPattern) ||
                    string.Equals(normalizedManual, player.Circulator.PreferredPattern, StringComparison.OrdinalIgnoreCase))
                {
                    player.Circulator.SyncPreferredPattern(normalizedManual);
                }

                player.IsDirtyForPersistence = true;
            }
        }
        var tech = CyclingTechniques.Get(activeTechniqueId);
        var flowMult = isManualFlow ? Math.Clamp(player.Circulator.FlowQuality, 0.35f, 1.50f) : 1.0f;
        var rhythmStrainMult = isManualFlow ? (1.15f - 0.35f * player.Circulator.BreathSyncScore) : 1.0f;
        var loopBonusDt = isManualFlow && loopCompleted && player.Circulator.FlowQuality >= 0.65f ? dt * 1.8f : 0f;
        // Ravenous = Expand↔Contract gulp; Aspect Imprint = stable outer soak. Same pipeline, distinct feel multipliers.
        var ravenousPumpMult = 1f;
        var aspectSoakMult = 1f;
        if (isManualFlow)
        {
            var swing = player.Circulator.RecentRadialSwing;
            var radius = player.Circulator.StreamRadius;
            if (string.Equals(tech.Id, CyclingTechniques.RavenousDraw, StringComparison.OrdinalIgnoreCase))
            {
                ravenousPumpMult = Math.Clamp(0.55f + swing * 1.7f, 0.55f, 1.50f);
                // Sitting still on one ring while Ravenous is selected feels harsh — push the player to pump.
                if (swing < 0.18f)
                {
                    rhythmStrainMult *= 1.18f;
                }
            }
            else if (string.Equals(tech.Id, CyclingTechniques.AspectImprint, StringComparison.OrdinalIgnoreCase))
            {
                var stability = Math.Clamp(1.45f - swing * 2.4f, 0.40f, 1.45f);
                var outer = Math.Clamp((radius - 0.48f) / 0.42f, 0.30f, 1.30f);
                aspectSoakMult = stability * outer;
                // Pumping while imprinting wastes the soak — add turbulence strain.
                if (swing >= 0.28f)
                {
                    rhythmStrainMult *= 1.22f;
                }
            }
        }

        var effectiveDt = (dt + loopBonusDt) * flowMult;

        // Determine effective incoming aspect (Refining Filter isolates a chosen aspect from mixed ambient aura).
        var purifyTarget = !string.IsNullOrWhiteSpace(core.TargetPurifyAspect)
            ? AuraAspects.Normalize(core.TargetPurifyAspect)
            : CoreAspectMix.GetDominantAspect(coreMix);

        string effectiveAspect = ambient.Aspect;
        string? effectiveSecondary = ambient.SecondaryAspect;
        float effectiveSecondaryRatio = ambient.SecondaryRatio;
        float filterYieldShare = 1f;
        bool purifierFoundTarget = false;

        if (tech.IsPurifier && hasUsableAura)
        {
            if (string.Equals(ambient.Aspect, purifyTarget, StringComparison.OrdinalIgnoreCase))
            {
                effectiveAspect = purifyTarget;
                effectiveSecondary = null;
                effectiveSecondaryRatio = 0f;
                filterYieldShare = 1f - ambient.SecondaryRatio;
                purifierFoundTarget = true;
            }
            else if (!string.IsNullOrWhiteSpace(ambient.SecondaryAspect) &&
                     string.Equals(ambient.SecondaryAspect, purifyTarget, StringComparison.OrdinalIgnoreCase))
            {
                effectiveAspect = purifyTarget;
                effectiveSecondary = null;
                effectiveSecondaryRatio = 0f;
                filterYieldShare = Math.Clamp(ambient.SecondaryRatio, 0.15f, 0.50f);
                purifierFoundTarget = true;
            }
        }

        var isOpposite = hasUsableAura && CoreAspectMix.HasOppositeTo(coreMix, effectiveAspect);
        var matchWeight = CoreAspectMix.GetWeight(coreMix, effectiveAspect);
        var coreIsPure = CoreAspectMix.IsPure(coreMix);
        var isHarmonious = hasUsableAura && !isOpposite && matchWeight >= 0.60f;
        var isCompatibleShift = hasUsableAura && !isOpposite && matchWeight < 0.98f;

        if (!hasUsableAura)
        {
            player.AuraResonanceStatus = coreIsPure ? "Internal" : "Depleted";
        }
        else if (tech.IsPurifier && purifierFoundTarget)
        {
            player.AuraResonanceStatus = "Filtering";
        }
        else if (isOpposite)
        {
            player.AuraResonanceStatus = "Opposed";
        }
        else if (isHarmonious && string.IsNullOrWhiteSpace(effectiveSecondary))
        {
            player.AuraResonanceStatus = "Harmonious";
        }
        else
        {
            player.AuraResonanceStatus = "Attuning";
        }

        // Enforce Focus guard: cannot Focus when active core's Madra is <= 0.
        if (effectiveAction == CoreAction.Focus && core.MadraCurrent <= 0.05f)
        {
            if (player.ActiveAction == CoreAction.Focus)
            {
                player.ActiveAction = CoreAction.None;
            }
            effectiveAction = CoreAction.None;
        }

        // Handle active Channel Burn lockout first (overcharge stays intact—no decay).
        if (player.BurnSecondsRemaining > 0f)
        {
            player.BurnSecondsRemaining = MathF.Max(0f, player.BurnSecondsRemaining - dt);
            player.ActiveAction = CoreAction.None;
            player.Circulator.ResetControls();
            ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - ch.ChannelRecoveryRate * 1.15f * _tuning.ChannelRecoveryMultiplier * dt);
            ch.SyncMirrorsFromActiveCore();
            player.IsDirtyForPersistence = true;
            return;
        }

        if (turbulenceStrain > 0f)
        {
            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + turbulenceStrain * ResolveChannelStrainMultiplierLocked(player));
            player.IsDirtyForPersistence = true;
        }

        // Passive core Madra trickle runs independently for EVERY core owned by the character
        // (never overcharges past each core's MadraMax). Madra Regen skill soft-scales the trickle.
        var madraRegenSkillMult = PlayerStatRules.ResolveMadraRegenMultiplier(PlayerStatRules.Resolve(ch, _tuning));
        foreach (var c in ch.Cores)
        {
            var isFocusingThisCore = c.Id == core.Id && effectiveAction == CoreAction.Focus;
            if (!isFocusingThisCore && c.MadraCurrent < c.MadraMax)
            {
                var passiveRegen = (c.MadraRegenRate + c.MadraMax * CoreRegenCapacityRatio) * BasePassiveMadraRegenScale *
                    _tuning.PassiveMadraRegenMultiplier * madraRegenSkillMult * dt;
                c.MadraCurrent = MathF.Min(c.MadraMax, c.MadraCurrent + passiveRegen);
                UpdateSwingFatigueResets(c);
                player.IsDirtyForPersistence = true;
            }
        }

        // Negative Madra on the active core stretches MadraMax slightly (subject to UnderchargeFatigue)
        // while inflicting heavier Channel Strain than anything else if pushed.
        var isNegative = core.MadraCurrent < 0f;
        if (isNegative && core.MadraMax < _tuning.MaxCoreCapacityCap)
        {
            var underEff = GetFatigueEfficiency(core.UnderchargeFatigue);
            if (underEff > 0.001f)
            {
                core.MadraMax = MathF.Min(
                    _tuning.MaxCoreCapacityCap,
                    core.MadraMax + UnderchargeBaseGrowthPerSecond * underEff * core.CoreGrowthMultiplier * tech.CoreGrowthMultiplier * _tuning.MadraCapExpansionMultiplier * dt);
                core.UnderchargeFatigue = MathF.Min(1f, core.UnderchargeFatigue + UnderchargeFatiguePerSecond * tech.FatigueBuildMultiplier * dt);
                player.IsDirtyForPersistence = true;
            }
        }

        if (effectiveAction == CoreAction.Cycle)
        {
            player.CoreSwitchStressWindow = CoreSwitchWindowSeconds;
            // Soft Madra Regen skill XP — throttled so cycling is a long climb, not a wiki dump.
            player.MadraRegenXpAccumulator += dt;
            if (player.MadraRegenXpAccumulator >= 2.5f)
            {
                player.MadraRegenXpAccumulator = 0f;
                GrantSkillXpLocked(player, SkillActionKinds.CycleMadra);
            }

            var fullnessRatio = core.MadraMax > 0f ? core.MadraCurrent / core.MadraMax : 0f;
            var isOvercharging = core.MadraCurrent >= core.MadraMax;

            // Strain curve uses core's CoreSwingThreshold: gentle below threshold, moderate above,
            // steep while overcharging, and severest when pulling out of negative Madra.
            float baseCycleStrain = isNegative
                ? 5.5f
                : fullnessRatio < core.CoreSwingThreshold
                    ? 0.55f
                    : isOvercharging
                        ? 3.2f
                        : 1.35f;

            float madraGain = 0f;
            float strainGainRate = baseCycleStrain * tech.StrainMultiplier * rhythmStrainMult;
            float relativeDensity = 0f;
            float consumedAura = 0f;

            if (hasUsableAura)
            {
                var requestedAura = (isOpposite
                    ? OpposedAuraDrawPerSecond * dt
                    : BaseCycleAuraDrawPerSecond * core.CycleEfficiencyMultiplier * tech.AuraDrawRateMultiplier *
                      ravenousPumpMult * BaseCyclingIntakeScale * _tuning.CyclingIntakeMultiplier * effectiveDt);

                var drawn = _auraField.ConsumeAt(ch.ZoneId, ch.X, ch.Y, requestedAura, GetAuraRelativeZ(ch));
                consumedAura = drawn.ConsumedAmount;
                player.LastAmbientAmount = drawn.RemainingAmount;
                if (drawn.RemainingAmount <= VitalAuraField.MinUsableAmount)
                {
                    player.LastAmbientDensity = 0f;
                    player.LastAmbientSecondaryAspect = null;
                }

                // Compare ambient aura density directly against this core's continuous CoreDensity rating.
                var coreDensityRating = CoreDensityScale.ToDensityRating(core.CoreDensity);
                relativeDensity = Math.Clamp(drawn.Density / MathF.Max(0.1f, coreDensityRating), 0.20f, 3.5f);
                var effectiveConsumed = consumedAura * tech.AuraToMadraEfficiency * filterYieldShare;

                if (isOpposite)
                {
                    madraGain = consumedAura * 0.15f;
                    strainGainRate = MathF.Max(strainGainRate, 6.0f * tech.StrainMultiplier);
                }
                else
                {
                    // Harmonious vs foreign-aspect intake yield
                    var hasPure = CoreAspectMix.GetWeight(coreMix, AuraAspects.Pure) > 0.05f;
                    var aspectYieldFactor = isHarmonious
                        ? 1.0f
                        : hasPure
                            ? 0.65f
                            : 0.48f;
                    madraGain = effectiveConsumed * relativeDensity * aspectYieldFactor;

                    if (!isHarmonious)
                    {
                        strainGainRate += (hasPure ? 0.4f : 1.2f) * tech.StrainMultiplier * rhythmStrainMult;
                    }

                    // Refining Filter purifies a mixed core toward the target aspect (and rejects unwanted secondary aura).
                    if (tech.IsPurifier)
                    {
                        var purifyResistance = CoreDensityScale.GetAffinityShiftResistance(core.CoreDensity);
                        CoreAspectMix.PurifyToward(coreMix, purifyTarget, (PurifyProgressPerSecond * _tuning.AffinityShiftSpeedMultiplier / purifyResistance) * effectiveDt);

                        if (purifierFoundTarget && CoreAspectMix.GetWeight(coreMix, purifyTarget) < 0.98f)
                        {
                            var targetRatioMult = CoreAspectMix.GetTargetRatioSpeedMultiplier(coreMix, targetMix, purifyTarget);
                            var shiftBase = (hasPure ? PureShiftPerSecond : AspectShiftPerSecond) * _tuning.AffinityShiftSpeedMultiplier;
                            var drawFrac = requestedAura > 0f ? Math.Clamp(consumedAura / requestedAura, 0f, 1f) : 0f;
                            var blendDelta = ((shiftBase * tech.AffinityShiftMultiplier * targetRatioMult *
                                (0.5f + MathF.Min(2.5f, drawn.Density)) * drawFrac) /
                                (purifyResistance * 100f)) * effectiveDt;
                            CoreAspectMix.BlendIn(coreMix, purifyTarget, blendDelta);
                        }
                    }
                    else
                    {
                        // Standard/Imprint/etc.: blend primary (and optional compatible secondary) ambient aspect into the core mix.
                        // If a TargetAspectRatio is set, moving toward the goal is easier (1.65x) and drifting away/overshooting is harder (0.30x).
                        var densityResistance = CoreDensityScale.GetAffinityShiftResistance(core.CoreDensity);
                        var shiftBase = (hasPure ? PureShiftPerSecond : AspectShiftPerSecond) * _tuning.AffinityShiftSpeedMultiplier;
                        var drawFrac = requestedAura > 0f ? Math.Clamp(consumedAura / requestedAura, 0f, 1f) : 0f;
                        var primaryShare = 1f - effectiveSecondaryRatio;

                        if (isCompatibleShift)
                        {
                            var primaryRatioMult = CoreAspectMix.GetTargetRatioSpeedMultiplier(coreMix, targetMix, effectiveAspect);
                            var blendDelta = ((shiftBase * tech.AffinityShiftMultiplier * aspectSoakMult * primaryRatioMult * primaryShare *
                                (0.5f + MathF.Min(2.5f, drawn.Density)) * drawFrac) /
                                (densityResistance * 100f)) * effectiveDt;
                            CoreAspectMix.BlendIn(coreMix, effectiveAspect, blendDelta);
                        }

                        if (!string.IsNullOrWhiteSpace(effectiveSecondary) &&
                            effectiveSecondaryRatio > 0.05f &&
                            !CoreAspectMix.HasOppositeTo(coreMix, effectiveSecondary))
                        {
                            var secondaryRatioMult = CoreAspectMix.GetTargetRatioSpeedMultiplier(coreMix, targetMix, effectiveSecondary);
                            var secDelta = ((shiftBase * tech.AffinityShiftMultiplier * aspectSoakMult * secondaryRatioMult * effectiveSecondaryRatio *
                                (0.5f + MathF.Min(2.5f, drawn.Density)) * drawFrac) /
                                (densityResistance * 100f)) * effectiveDt;
                            CoreAspectMix.BlendIn(coreMix, effectiveSecondary, secDelta);
                        }
                    }

                    // Wellspring cycling invests effort into permanently growing this core's passive MadraRegenRate.
                    if (tech.PassiveRegenGrowthPerSecond > 0f && core.MadraRegenRate < CyclingTechniques.MaxPassiveRegenRate)
                    {
                        var regenDiminish = MathF.Max(0.15f, 1f - (core.MadraRegenRate / (CyclingTechniques.MaxPassiveRegenRate + 2f)));
                        core.MadraRegenRate = MathF.Min(
                            CyclingTechniques.MaxPassiveRegenRate,
                            core.MadraRegenRate + tech.PassiveRegenGrowthPerSecond * regenDiminish * BaseCyclingIntakeScale * _tuning.CyclingIntakeMultiplier * effectiveDt);
                    }
                }
            }
            else
            {
                // No ambient Vital Aura here: Pure cores circulate & overcharge internally (there is no Pure aura in the world),
                // while aspected cores receive only minimal trickle unless using Wellspring/RefiningFilter internally.
                madraGain = coreIsPure
                    ? (core.MadraRegenRate * 1.4f + 0.45f) * core.CycleEfficiencyMultiplier * tech.AuraToMadraEfficiency * BaseCyclingIntakeScale * _tuning.CyclingIntakeMultiplier * effectiveDt
                    : DepletedGroundCycleMadraPerSec * core.CycleEfficiencyMultiplier * tech.AuraDrawRateMultiplier * BaseCyclingIntakeScale * _tuning.CyclingIntakeMultiplier * effectiveDt;

                if (tech.IsPurifier)
                {
                    var purifyResistance = CoreDensityScale.GetAffinityShiftResistance(core.CoreDensity);
                    CoreAspectMix.PurifyToward(coreMix, purifyTarget, (PurifyProgressPerSecond * 0.75f * _tuning.AffinityShiftSpeedMultiplier / purifyResistance) * effectiveDt);
                }

                if (tech.PassiveRegenGrowthPerSecond > 0f && core.MadraRegenRate < CyclingTechniques.MaxPassiveRegenRate)
                {
                    var regenDiminish = MathF.Max(0.15f, 1f - (core.MadraRegenRate / (CyclingTechniques.MaxPassiveRegenRate + 2f)));
                    // Dry-ground internal cycling still strengthens passive regen, just slower than cycling rich ambient aura.
                    var internalBonus = coreIsPure ? 0.65f : 0.45f;
                    core.MadraRegenRate = MathF.Min(
                        CyclingTechniques.MaxPassiveRegenRate,
                        core.MadraRegenRate + tech.PassiveRegenGrowthPerSecond * internalBonus * regenDiminish * BaseCyclingIntakeScale * _tuning.CyclingIntakeMultiplier * effectiveDt);
                }
            }

            // Persist updated aspect composition & sync attunement progress readout cleanly from the mix.
            core.AspectCompositionJson = CoreAspectMix.Serialize(coreMix);
            SyncAttunementReadout(ch, coreMix, effectiveAspect, isOpposite);

            // Core capacity expansion:
            // 1. Overcharging with Vital Aura (or Pure internal overcharge) stretches MadraMax at full speed.
            // 2. Internal dry-ground / non-overcharged cycling (e.g., Purification Wheel with no aura, like Lindon)
            //    still slowly presses your own Madra against the core walls to stretch MadraMax (~0.30x slower so Aura stays vital!).
            var canOverchargeHere = !isOpposite && (consumedAura > 0f || coreIsPure);
            if (isOvercharging && canOverchargeHere)
            {
                madraGain *= 0.55f;
                if (core.MadraMax < _tuning.MaxCoreCapacityCap)
                {
                    var overEff = GetFatigueEfficiency(core.OverchargeFatigue);
                    if (overEff > 0.001f)
                    {
                        var auraBonus = consumedAura > 0f
                            ? (isHarmonious ? Math.Clamp(relativeDensity, 0.4f, 2.2f) : 0.65f)
                            : 0.75f; // Internal Pure core overcharge circulation
                        core.MadraMax = MathF.Min(
                            _tuning.MaxCoreCapacityCap,
                            core.MadraMax + OverchargeBaseGrowthPerSecond * auraBonus * overEff * core.CoreGrowthMultiplier * tech.CoreGrowthMultiplier * _tuning.MadraCapExpansionMultiplier * effectiveDt);
                        core.OverchargeFatigue = MathF.Min(1f, core.OverchargeFatigue + OverchargeFatiguePerSecond * tech.FatigueBuildMultiplier * dt);
                    }
                }
            }
            else if (!isOpposite && core.MadraCurrent > 0.05f && tech.CoreGrowthMultiplier >= 0.70f && core.MadraMax < _tuning.MaxCoreCapacityCap)
            {
                // Internal dry-ground / sub-capacity grinding: stretches MadraMax slowly using your own stored Madra!
                var overEff = GetFatigueEfficiency(core.OverchargeFatigue);
                if (overEff > 0.001f)
                {
                    var fullnessFactor = Math.Clamp(core.MadraCurrent / MathF.Max(1f, core.MadraMax), 0.25f, 1.0f);
                    var internalScale = hasUsableAura ? 0.22f : 0.30f; // Slower than aura overcharging so finding Vital Aura remains essential
                    core.MadraMax = MathF.Min(
                        _tuning.MaxCoreCapacityCap,
                        core.MadraMax + OverchargeBaseGrowthPerSecond * internalScale * fullnessFactor * overEff * core.CoreGrowthMultiplier * tech.CoreGrowthMultiplier * _tuning.MadraCapExpansionMultiplier * effectiveDt);
                    core.OverchargeFatigue = MathF.Min(1f, core.OverchargeFatigue + OverchargeFatiguePerSecond * 0.35f * tech.FatigueBuildMultiplier * dt);
                }
            }

            var overfillMax = core.MadraMax * core.OverchargeLimitRatio;
            var cap = canOverchargeHere ? overfillMax : core.MadraMax;
            if (core.MadraCurrent < cap)
            {
                core.MadraCurrent = MathF.Min(cap, core.MadraCurrent + madraGain);
            }

            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + strainGainRate * ResolveChannelStrainMultiplierLocked(player) * dt);
            ch.LastSeenAt = now;
            player.IsDirtyForPersistence = true;
        }
        else if (effectiveAction == CoreAction.Focus)
        {
            player.CoreSwitchStressWindow = CoreSwitchWindowSeconds;
            var (_, stageCeiling) = CoreDensityScale.GetStageRange(ch.Stage);

            // Focus requires positive Madra and compresses up to the current stage's density breakpoint.
            if (core.MadraCurrent > 0.05f && core.CoreDensity < stageCeiling)
            {
                var madraSpent = MathF.Min(core.MadraCurrent, FocusMadraCostPerSecond * effectiveDt);
                var spendRatio = effectiveDt > 0f ? madraSpent / (FocusMadraCostPerSecond * effectiveDt) : 0f;
                var pressureBonus = core.MadraCurrent >= core.MadraMax ? 1.3f : 1.0f;
                var focusStrainRate = (core.MadraCurrent >= core.MadraMax ? 4.0f : 3.2f) * rhythmStrainMult;

                core.MadraCurrent = MathF.Max(0f, core.MadraCurrent - madraSpent);
                core.CoreDensity = MathF.Min(
                    stageCeiling,
                    core.CoreDensity + FocusDensityGainPerSecond * _tuning.FocusSpeedMultiplier * spendRatio * pressureBonus * core.FocusEfficiencyMultiplier * effectiveDt);
                ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + focusStrainRate * ResolveChannelStrainMultiplierLocked(player) * dt);
                ch.LastSeenAt = now;
                player.IsDirtyForPersistence = true;

                if (core.MadraCurrent <= 0.05f)
                {
                    player.ActiveAction = CoreAction.None;
                }
            }
            else
            {
                if (core.MadraCurrent <= 0.05f)
                {
                    player.ActiveAction = CoreAction.None;
                }
                if (ch.ChannelHeat > 0f)
                {
                    ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - ch.ChannelRecoveryRate * _tuning.ChannelRecoveryMultiplier * dt);
                    player.IsDirtyForPersistence = true;
                }
            }
        }
        else
        {
            // Idle: channels recover using character's ChannelRecoveryRate (slower while in negative Madra);
            // overcharge is preserved with zero decay.
            if (ch.ChannelHeat > 0f)
            {
                var heatBefore = ch.ChannelHeat;
                var recoveryRate = (isNegative ? ch.ChannelRecoveryRate * 0.45f : ch.ChannelRecoveryRate) * _tuning.ChannelRecoveryMultiplier;
                ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - recoveryRate * dt);
                // Channel Toughness grows by enduring elevated heat, then recovering — small pulses only.
                if (heatBefore >= 35f)
                {
                    player.ChannelToughnessXpAccumulator += dt;
                    if (player.ChannelToughnessXpAccumulator >= 3.0f)
                    {
                        player.ChannelToughnessXpAccumulator = 0f;
                        GrantSkillXpLocked(player, SkillActionKinds.EndureStrain);
                    }
                }

                player.IsDirtyForPersistence = true;
            }
        }

        UpdateSwingFatigueResets(core);
        ch.SyncMirrorsFromActiveCore();

        if (ch.ChannelHeat >= 100f)
        {
            player.BurnSecondsRemaining = _tuning.BurnLockoutSeconds;
            player.ActiveAction = CoreAction.None;
            player.IsDirtyForPersistence = true;
            GrantSkillXpLocked(player, SkillActionKinds.EndureStrain, difficultyScale: 1.25f);
        }
    }

    private static void SyncAttunementReadout(
        PlayerCharacter ch,
        IReadOnlyDictionary<string, float> coreMix,
        string incomingAspect,
        bool isOpposite)
    {
        if (isOpposite)
        {
            ch.AttunementAspect = null;
            ch.AttunementProgress = 0f;
            return;
        }

        var incomingWeight = CoreAspectMix.GetWeight(coreMix, incomingAspect);
        if (incomingWeight >= 0.001f && incomingWeight < 0.98f)
        {
            ch.AttunementAspect = AuraAspects.Normalize(incomingAspect);
            ch.AttunementProgress = MathF.Round(incomingWeight * 100f, 1);
        }
        else
        {
            ch.AttunementAspect = null;
            ch.AttunementProgress = 0f;
        }
    }

    private static bool CanStageSplitCore(string? stage) =>
        string.Equals(stage, "Foundation", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(stage, "Copper", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resets overcharge growth fatigue once Madra drops below the core's <see cref="PlayerCore.CoreSwingThreshold"/>,
    /// and resets undercharge growth fatigue once Madra rises above that same threshold.
    /// </summary>
    private static void UpdateSwingFatigueResets(PlayerCore core)
    {
        var swingPoint = core.MadraMax * core.CoreSwingThreshold;
        if (core.MadraCurrent < swingPoint && core.OverchargeFatigue > 0f)
        {
            core.OverchargeFatigue = 0f;
        }

        if (core.MadraCurrent > swingPoint && core.UnderchargeFatigue > 0f)
        {
            core.UnderchargeFatigue = 0f;
        }
    }

    private static float GetFatigueEfficiency(float fatigue)
    {
        var remaining = Math.Clamp(1f - fatigue, 0f, 1f);
        return remaining * remaining;
    }

    private void SanitizeCharacterStats(PlayerCharacter ch)
    {
        if (ch.ChannelStrainMultiplier <= 0f) ch.ChannelStrainMultiplier = 1.0f;
        if (ch.ChannelRecoveryRate <= 0f) ch.ChannelRecoveryRate = 3.5f;
        var stageMaxHp = PlayerStatRules.ResolveMaxHealth(ch, _tuning);
        if (MathF.Abs(ch.MaxHealth - stageMaxHp) > 0.05f)
        {
            var ratio = ch.MaxHealth > 0f && ch.Health > 0f ? Math.Clamp(ch.Health / ch.MaxHealth, 0f, 1f) : 1f;
            ch.MaxHealth = stageMaxHp;
            ch.Health = MathF.Max(1f, MathF.Round(stageMaxHp * ratio, 1));
        }
        else if (ch.Health <= 0f || ch.Health > ch.MaxHealth)
        {
            ch.Health = ch.MaxHealth;
        }
        if (ch.CoreSplitRetentionRatio < 0.25f || ch.CoreSplitRetentionRatio > 0.50f) ch.CoreSplitRetentionRatio = 0.40f;
        if (ch.CoreSwitchStrainCost < 0f || ch.CoreSwitchStrainCost > 60f) ch.CoreSwitchStrainCost = 14.0f;

        ch.EnsureActiveCore();
        for (var i = 0; i < ch.Cores.Count; i++)
        {
            var core = ch.Cores[i];
            core.CharacterId = ch.Id;
            core.CoreIndex = i;
            if (string.IsNullOrWhiteSpace(core.Name))
            {
                core.Name = i == 0 ? "Primary Core" : i == 1 ? "Twin Core" : $"Core {i + 1}";
            }

            var parsedMix = CoreAspectMix.Parse(core.AspectCompositionJson, ch.CoreAspect);
            core.AspectCompositionJson = CoreAspectMix.Serialize(parsedMix);
            core.ActiveCyclingTechnique = CyclingTechniques.Normalize(core.ActiveCyclingTechnique);
            if (!string.IsNullOrWhiteSpace(core.TargetPurifyAspect) && !AuraAspects.IsValid(core.TargetPurifyAspect))
            {
                core.TargetPurifyAspect = null;
            }

            core.CoreDensity = CoreDensityScale.AlignToStage(ch.Stage, core.CoreDensity);
            if (core.MadraMax < 20f) core.MadraMax = 100f;
            if (core.CoreSwingThreshold <= 0.05f || core.CoreSwingThreshold >= 0.95f) core.CoreSwingThreshold = 0.50f;
            if (core.OverchargeLimitRatio <= 1.0f) core.OverchargeLimitRatio = 1.25f;
            if (core.UnderchargeLimitRatio <= 0f) core.UnderchargeLimitRatio = 0.25f;
            if (core.MadraRegenRate <= 0f) core.MadraRegenRate = 0.18f;
            if (core.CycleEfficiencyMultiplier <= 0f) core.CycleEfficiencyMultiplier = 1.0f;
            if (core.FocusEfficiencyMultiplier <= 0f) core.FocusEfficiencyMultiplier = 1.0f;
            if (core.CoreGrowthMultiplier <= 0f) core.CoreGrowthMultiplier = 1.0f;
            core.OverchargeFatigue = Math.Clamp(core.OverchargeFatigue, 0f, 1f);
            core.UnderchargeFatigue = Math.Clamp(core.UnderchargeFatigue, 0f, 1f);
        }

        // Ensure every bound technique belongs to a valid core on this character (migrating any legacy Guid.Empty rows).
        var validCoreIds = ch.Cores.Select(c => c.Id).ToHashSet();
        var defaultCore = ch.EnsureActiveCore();
        foreach (var tech in ch.Techniques)
        {
            tech.CharacterId = ch.Id;
            if (tech.CoreId == Guid.Empty || !validCoreIds.Contains(tech.CoreId))
            {
                var matchingCore = ch.Cores.FirstOrDefault(c =>
                    CoreAspectMix.GetWeight(CoreAspectMix.Parse(c.AspectCompositionJson), tech.Aspect) >= 0.15f);
                tech.CoreId = (matchingCore ?? defaultCore).Id;
            }
        }

        ch.SyncMirrorsFromActiveCore();
    }

    private void StepActiveEffects(float dt)
    {
        var now = DateTime.UtcNow;

        // Player passive health regeneration (out of combat) & defeated respawn timer
        foreach (var player in _players.Values)
        {
            var ch = player.Character;
            if (player.RespawnSecondsRemaining > 0f)
            {
                player.RespawnSecondsRemaining = MathF.Max(0f, player.RespawnSecondsRemaining - dt);
                if (player.RespawnSecondsRemaining <= 0f)
                {
                    ch.Health = ch.MaxHealth;
                    float spawnX = 0f;
                    float spawnY = 0f;
                    if (_chunkWorld.TryGetPlacement(ch.ZoneId, out var spawnPlacement))
                    {
                        spawnX = spawnPlacement.OriginGX;
                        spawnY = spawnPlacement.OriginGY;
                    }

                    var spawnZ = ResolveSupportZGlobalLocked(spawnX, spawnY);
                    var nextChunk = ChunkCoord.FromPosition(spawnX, spawnY);
                    if (nextChunk != player.CurrentChunk)
                    {
                        _spatialGrid.Move(player.CurrentChunk, nextChunk, player.Session.ConnectionId);
                        player.CurrentChunk = nextChunk;
                    }
                    ch.X = spawnX;
                    ch.Y = spawnY;
                    ch.Z = spawnZ;
                    ch.LastSeenAt = now;
                    player.IsDirtyForPersistence = true;
                }
                continue;
            }

            if (player.SecondsSinceDamaged < 10f)
            {
                player.SecondsSinceDamaged += dt;
            }

            if (ch.Health < ch.MaxHealth && player.SecondsSinceDamaged >= 4.0f)
            {
                var hpRegen = PlayerStatRules.ResolveHealthRegenPerSecond(ch, _tuning);
                ch.Health = MathF.Min(ch.MaxHealth, ch.Health + hpRegen * dt);
                player.IsDirtyForPersistence = true;
            }

            // Climb-first hunger / thirst drain (no death; soft move penalty only when low).
            var hungerBefore = ch.Hunger;
            var thirstBefore = ch.Thirst;
            SurvivalNeedsRules.TickDrain(ch, dt);
            if (MathF.Abs(ch.Hunger - hungerBefore) > 0.001f || MathF.Abs(ch.Thirst - thirstBefore) > 0.001f)
            {
                player.IsDirtyForPersistence = true;
            }
        }

        for (var i = _activeEffects.Count - 1; i >= 0; i--)
        {
            var effect = _activeEffects[i];
            effect.AgeSeconds += dt;
            if (effect.AgeSeconds >= effect.DurationSeconds)
            {
                _activeEffects.RemoveAt(i);
            }
        }

        for (var i = _forgedConstructs.Count - 1; i >= 0; i--)
        {
            var construct = _forgedConstructs[i];
            construct.AgeSeconds += dt;
            construct.PulseTimer += dt;
            if (construct.PulseTimer >= 0.70f &&
                !string.Equals(construct.Shape, ForgerShapes.Shield, StringComparison.OrdinalIgnoreCase))
            {
                construct.PulseTimer = 0f;
                ApplyAreaSkillDamageLocked(
                    construct.OwnerCharacterId,
                    construct.ZoneId,
                    construct.X,
                    construct.Y,
                    construct.Z,
                    construct.Radius + 0.3f,
                    construct.Aspect,
                    baseDamage: 5.88f,
                    casterCoreDensity: construct.CasterCoreDensity,
                    powerMultiplier: construct.PowerMultiplier,
                    aspectPotency: construct.AspectPotency,
                    damageTerrain: false,
                    now: now);
            }
            if (construct.AgeSeconds >= construct.DurationSeconds)
            {
                _forgedConstructs.RemoveAt(i);
            }
        }

        TickFloraGrowthLocked(dt);
        TickThornvineHazardsLocked(dt, now);

        for (var i = _rulerZones.Count - 1; i >= 0; i--)
        {
            var zone = _rulerZones[i];
            zone.AgeSeconds += dt;
            zone.PulseTimer += dt;
            if (zone.PulseTimer >= 0.80f)
            {
                zone.PulseTimer = 0f;
                if (zone.IsHealingDomain)
                {
                    ApplyAreaLifeHealLocked(
                        zone.OwnerCharacterId,
                        zone.ZoneId,
                        zone.CenterX,
                        zone.CenterY,
                        zone.CenterZ,
                        zone.Radius,
                        healAmount: 7.5f * zone.PowerMultiplier,
                        overhealFraction: 0.30f);
                }
                else
                {
                    ApplyAreaSkillDamageLocked(
                        zone.OwnerCharacterId,
                        zone.ZoneId,
                        zone.CenterX,
                        zone.CenterY,
                        zone.CenterZ,
                        zone.Radius,
                        zone.Aspect,
                        baseDamage: 6.86f,
                        casterCoreDensity: zone.CasterCoreDensity,
                        powerMultiplier: zone.PowerMultiplier,
                        aspectPotency: zone.AspectPotency,
                        damageTerrain: true,
                        now: now);
                }
            }
            if (zone.AgeSeconds >= zone.DurationSeconds)
            {
                _rulerZones.RemoveAt(i);
            }
        }

        for (var i = _damageEvents.Count - 1; i >= 0; i--)
        {
            var ev = _damageEvents[i];
            ev.AgeSeconds += dt;
            if (ev.AgeSeconds >= ev.DurationSeconds)
            {
                _damageEvents.RemoveAt(i);
            }
        }

        StepWorldFieldsLocked(dt, now);
    }

    private float GetWorldFieldMovePenaltyLocked(SimulatedPlayer player)
    {
        var ch = player.Character;
        float penalty = 0f;
        foreach (var field in _worldFields)
        {
            if (!string.Equals(field.Kind, WorldFieldKinds.Puddle, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(field.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(field.Z - ch.Z) > 0.85f)
            {
                continue;
            }

            var dx = ch.X - field.X;
            var dy = ch.Y - field.Y;
            var r = field.Radius;
            if (dx * dx + dy * dy <= r * r)
            {
                penalty = MathF.Max(penalty, field.Rules.MoveSpeedPenalty * Math.Clamp(field.Intensity, 0.4f, 1.5f));
            }
        }

        return penalty;
    }

    private void SpawnOrReinforceWorldFieldLocked(
        string kind,
        string source,
        string aspect,
        string zoneId,
        float x,
        float y,
        float z,
        float intensity,
        float radiusScale,
        float durationScale,
        Guid? ownerCharacterId)
    {
        z = ResolveSpellWorldZLocked(zoneId, x, y, z);
        var rules = WorldFieldEffectCatalog.Resolve(kind);
        var mergeR = WorldFieldEffectCatalog.MergeRadius;
        var mergeR2 = mergeR * mergeR;

        foreach (var existing in _worldFields)
        {
            if (!string.Equals(existing.Kind, rules.Kind, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(existing.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(existing.Z - z) > 0.6f)
            {
                continue;
            }

            var dx = existing.X - x;
            var dy = existing.Y - y;
            if (dx * dx + dy * dy > mergeR2)
            {
                continue;
            }

            existing.Intensity = MathF.Min(2.2f, existing.Intensity + intensity * 0.35f);
            existing.DurationSeconds = MathF.Max(
                existing.DurationSeconds,
                rules.DefaultDurationSeconds * Math.Clamp(durationScale, 0.5f, 2.0f));
            existing.AgeSeconds = MathF.Min(existing.AgeSeconds, existing.DurationSeconds * 0.35f);
            existing.Radius = MathF.Max(existing.Radius, rules.DefaultRadius * Math.Clamp(radiusScale, 0.6f, 1.8f));
            return;
        }

        EnforceWorldFieldCapLocked(zoneId, rules.Kind, rules.MaxPerZone);

        var spawnDurationScale = Math.Clamp(durationScale, 0.5f, 2.0f);
        // Fire (etc.) that lands on a resisting surface starts with a shorter fuse.
        if (string.Equals(rules.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase))
        {
            var material = ResolveSurfaceMaterialLocked(zoneId, x, y, z);
            var (mult, _) = CombatRules.EvaluateElementalMultiplier(
                aspect,
                material,
                defenderCoreAspect: null,
                weaknessMultiplierScale: _tuning.WeaknessMultiplierScale);
            if (mult <= WorldFieldEffectCatalog.ResistQuenchThreshold)
            {
                var resistStrength = Math.Clamp(1f - mult, 0.05f, 0.9f);
                spawnDurationScale *= Math.Clamp(1f - 0.55f * resistStrength, 0.35f, 1f);
            }
            else if (mult >= WorldFieldEffectCatalog.FuelMultiplierThreshold)
            {
                spawnDurationScale *= Math.Clamp(1f + 0.25f * (mult - 1f), 1f, 1.45f);
            }
        }

        _worldFields.Add(new ActiveWorldFieldEffect(
            FieldId: Guid.NewGuid(),
            OwnerCharacterId: ownerCharacterId,
            ZoneId: zoneId,
            Chunk: ChunkCoord.FromPosition(x, y),
            Kind: rules.Kind,
            Source: source,
            Aspect: aspect,
            X: MathF.Round(x, 2),
            Y: MathF.Round(y, 2),
            Z: MathF.Round(z, 2),
            Radius: MathF.Round(rules.DefaultRadius * Math.Clamp(radiusScale, 0.6f, 1.8f), 2),
            Intensity: Math.Clamp(intensity, 0.35f, 2.2f),
            DurationSeconds: rules.DefaultDurationSeconds * spawnDurationScale,
            Rules: rules));
    }

    private void SeedWorldFieldsInDiskLocked(
        string kind,
        string source,
        string aspect,
        string zoneId,
        float centerX,
        float centerY,
        float centerZ,
        float diskRadius,
        int count,
        float intensity,
        Guid? ownerCharacterId)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (float)(_fieldRng.NextDouble() * Math.PI * 2.0);
            var dist = (float)(_fieldRng.NextDouble()) * diskRadius;
            var x = centerX + MathF.Cos(angle) * dist;
            var y = centerY + MathF.Sin(angle) * dist;
            SpawnOrReinforceWorldFieldLocked(
                kind,
                source,
                aspect,
                zoneId,
                x,
                y,
                centerZ,
                intensity: intensity * (0.85f + 0.3f * (float)_fieldRng.NextDouble()),
                radiusScale: 0.9f + 0.25f * (float)_fieldRng.NextDouble(),
                durationScale: 0.95f + 0.2f * (float)_fieldRng.NextDouble(),
                ownerCharacterId: ownerCharacterId);
        }
    }

    /// <summary>
    /// Shared ground-offset for projectile / orb / domain / field placement — never bury under the heightfield.
    /// </summary>
    private float ResolveSpellWorldZLocked(string zoneId, float x, float y, float requestedZ)
    {
        var terrainZ = _worldMap.GetTerrainHeight(zoneId, x, y);
        return SpellPlacement.ResolveWorldZ(terrainZ, requestedZ);
    }

    private void EnforceWorldFieldCapLocked(string zoneId, string kind, int maxPerZone)
    {
        if (maxPerZone <= 0)
        {
            return;
        }

        var matching = _worldFields
            .Where(f =>
                string.Equals(f.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(f.Kind, kind, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.AgeSeconds)
            .ToList();

        while (matching.Count >= maxPerZone)
        {
            var oldest = matching[0];
            matching.RemoveAt(0);
            _worldFields.Remove(oldest);
        }
    }

    private int ExtinguishBurnsInRadiusLocked(string zoneId, float x, float y, float z, float radius)
    {
        var radiusSq = radius * radius;
        var removed = 0;
        for (var i = _worldFields.Count - 1; i >= 0; i--)
        {
            var field = _worldFields[i];
            if (!string.Equals(field.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(field.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(field.Z - z) > 0.9f)
            {
                continue;
            }

            var dx = field.X - x;
            var dy = field.Y - y;
            if (dx * dx + dy * dy > radiusSq)
            {
                continue;
            }

            _worldFields.RemoveAt(i);
            removed++;
        }

        return removed;
    }

    private void StepWorldFieldsLocked(float dt, DateTime now)
    {
        for (var i = _worldFields.Count - 1; i >= 0; i--)
        {
            var field = _worldFields[i];
            field.AgeSeconds += dt;
            field.PulseTimer += dt;

            if (field.Rules.EvaporatePerSecond > 0f)
            {
                field.Intensity = MathF.Max(0f, field.Intensity - field.Rules.EvaporatePerSecond * dt);
                if (field.Intensity <= 0.08f)
                {
                    _worldFields.RemoveAt(i);
                    continue;
                }
            }

            // Resisted surfaces (Fire on stone/terrain) quench every tick; fuel surfaces linger.
            ApplyWorldFieldSurfaceQuenchLocked(field, dt);
            if (field.Intensity <= 0.08f || field.AgeSeconds >= field.DurationSeconds)
            {
                _worldFields.RemoveAt(i);
                continue;
            }

            if (field.PulseTimer < field.Rules.PulseIntervalSeconds)
            {
                continue;
            }

            field.PulseTimer = 0f;

            if (field.Rules.DamagePerPulse > 0.01f)
            {
                ApplyAreaSkillDamageLocked(
                    field.OwnerCharacterId ?? Guid.Empty,
                    field.ZoneId,
                    field.X,
                    field.Y,
                    field.Z,
                    field.Radius,
                    field.Aspect,
                    baseDamage: field.Rules.DamagePerPulse * Math.Clamp(field.Intensity, 0.4f, 1.8f),
                    casterCoreDensity: 80f,
                    powerMultiplier: Math.Clamp(field.Intensity, 0.5f, 1.6f),
                    aspectPotency: 1f,
                    damageTerrain: string.Equals(field.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase),
                    now: now,
                    // Environment hazards hurt everyone in the footprint — including the creator.
                    damageCaster: true);
            }

            if (field.Rules.SpreadsSlowly &&
                field.Rules.SpreadChancePerPulse > 0f &&
                _fieldRng.NextDouble() < field.Rules.SpreadChancePerPulse * Math.Clamp(field.Intensity, 0.5f, 1.5f))
            {
                var angle = (float)(_fieldRng.NextDouble() * Math.PI * 2.0);
                var dist = field.Radius * (1.1f + 0.4f * (float)_fieldRng.NextDouble());
                SpawnOrReinforceWorldFieldLocked(
                    field.Kind,
                    field.Source,
                    field.Aspect,
                    field.ZoneId,
                    field.X + MathF.Cos(angle) * dist,
                    field.Y + MathF.Sin(angle) * dist,
                    field.Z,
                    intensity: field.Intensity * 0.65f,
                    radiusScale: 0.85f,
                    durationScale: 0.7f,
                    ownerCharacterId: field.OwnerCharacterId);
            }
        }
    }

    private void ApplyLifeHealLocked(
        SimulatedPlayer target,
        float healAmount,
        float overhealFraction,
        float? overhealCapOverride = null)
    {
        if (healAmount <= 0.01f || target.RespawnSecondsRemaining > 0f)
        {
            return;
        }

        var ch = target.Character;
        var room = MathF.Max(0f, ch.MaxHealth - ch.Health);
        var toHealth = MathF.Min(room, healAmount);
        ch.Health = MathF.Min(ch.MaxHealth, MathF.Round(ch.Health + toHealth, 1));

        var leftover = MathF.Max(0f, healAmount - toHealth);
        if (leftover > 0.05f && overhealFraction > 0f)
        {
            var cap = overhealCapOverride ?? MathF.Max(12f, ch.MaxHealth * 0.35f);
            var gained = leftover * Math.Clamp(overhealFraction, 0f, 1f);
            target.VitalOverflow = MathF.Min(cap, MathF.Round(target.VitalOverflow + gained, 1));
        }

        target.IsDirtyForPersistence = true;
    }

    private void ApplyAreaLifeHealLocked(
        Guid casterCharacterId,
        string zoneId,
        float centerX,
        float centerY,
        float centerZ,
        float radius,
        float healAmount,
        float overhealFraction)
    {
        var radiusSq = radius * radius;
        foreach (var target in _players.Values)
        {
            if (target.RespawnSecondsRemaining > 0f ||
                !string.Equals(target.Character.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(target.Character.Z - centerZ) > 0.95f)
            {
                continue;
            }

            // Sanctuary heals the caster and anyone in radius (friendly-fire free for Life).
            var dx = target.Character.X - centerX;
            var dy = target.Character.Y - centerY;
            if (dx * dx + dy * dy > radiusSq)
            {
                continue;
            }

            var scale = target.Character.Id == casterCharacterId ? 1f : 0.85f;
            ApplyLifeHealLocked(target, healAmount * scale, overhealFraction);
        }
    }

    private void ApplyAreaFloraHealLocked(
        string zoneId,
        float centerX,
        float centerY,
        float centerZ,
        float radius,
        float healAmount)
    {
        if (healAmount <= 0f)
        {
            return;
        }

        foreach (var tile in _worldMap.GetTilesInRadius(
                     zoneId,
                     centerX,
                     centerY,
                     centerZ,
                     radius,
                     InventoryRules.WorldContainerMaxVerticalDelta))
        {
            if (!WorldTileTypes.IsLivingFlora(tile.TileType))
            {
                continue;
            }

            TryHealFloraLocked(tile, healAmount);
        }
    }

    private bool TryHealFloraLocked(WorldTile tile, float healAmount)
    {
        if (!WorldTileTypes.IsLivingFlora(tile.TileType) || healAmount <= 0f)
        {
            return false;
        }

        var healed = false;
        if (_worldMap.TryRestoreTileHealth(
                tile.ZoneId,
                tile.TileX,
                tile.TileY,
                tile.Z,
                healAmount,
                out var updated) &&
            updated is not null)
        {
            // SQL dirty + tiny client patch — never bump _worldGeometryVersion (full Wei restream).
            _dirtyUpsertedTiles.Add(updated);
            QueueTileUpsertLocked(updated);
            healed = true;
            tile = updated;
        }

        if (FloraCatalog.MatureForm(tile.TileType) is not null &&
            tile.Health >= tile.MaxHealth - 0.05f &&
            _worldMap.TryPromoteFlora(tile.ZoneId, tile.TileX, tile.TileY, tile.Z, out var promoted) &&
            promoted is not null)
        {
            _dirtyUpsertedTiles.Add(promoted);
            QueueTileUpsertLocked(promoted);
            healed = true;
        }

        return healed;
    }

    private void TickFloraGrowthLocked(float dt)
    {
        _floraGrowthAccumulator += dt;
        if (_floraGrowthAccumulator < 0.5f)
        {
            return;
        }

        var step = _floraGrowthAccumulator;
        _floraGrowthAccumulator = 0f;
        var heal = FloraCatalog.NaturalGrowthPerSecond * step;
        var auraFloraTouched = false;
        foreach (var tile in _worldMap.SnapshotLivingFlora())
        {
            if (tile.Health >= tile.MaxHealth - 0.05f)
            {
                if (FloraCatalog.MatureForm(tile.TileType) is not null)
                {
                    TryHealFloraLocked(tile, 0.01f);
                }

                continue;
            }

            if (TryHealFloraLocked(tile, heal) && WorldTileTypes.IsAuraFlora(tile.TileType))
            {
                auraFloraTouched = true;
            }
        }

        if (auraFloraTouched)
        {
            SyncAuraFloraSourcesLocked();
        }
    }

    private void SyncAuraFloraSourcesLocked()
    {
        var living = _worldMap.SnapshotLivingFlora();
        var auraIds = new HashSet<Guid>();
        foreach (var tile in living)
        {
            if (!WorldTileTypes.IsAuraFlora(tile.TileType))
            {
                continue;
            }

            auraIds.Add(tile.Id);
            var source = SacredFloraCatalog.BuildSourceForTile(tile);
            var terrainZ = _worldMap.GetTerrainHeight(tile.ZoneId, tile.TileX + 0.5f, tile.TileY + 0.5f);
            source.Z = tile.Z - terrainZ;
            _auraField.UpsertSource(source);
        }

        foreach (var existing in _auraField.GetSources())
        {
            if (!string.Equals(existing.SourceKind, SacredFloraCatalog.AuraSourceKind, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!auraIds.Contains(existing.Id))
            {
                _auraField.RemoveSource(existing.Id);
            }
        }
    }

    private void TickThornvineHazardsLocked(float dt, DateTime now)
    {
        _thornvinePulseTimer += dt;
        if (_thornvinePulseTimer < FloraCatalog.ThornvinePulseSeconds)
        {
            return;
        }

        _thornvinePulseTimer = 0f;
        foreach (var tile in _worldMap.SnapshotLivingFlora())
        {
            if (!string.Equals(tile.TileType, WorldTileTypes.Thornvine, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var cx = tile.TileX + 0.5f;
            var cy = tile.TileY + 0.5f;
            var radiusSq = FloraCatalog.ThornvineRadius * FloraCatalog.ThornvineRadius;
            foreach (var target in _players.Values)
            {
                var thornZ = _worldMap.GetPropWorldZ(tile);
                if (target.RespawnSecondsRemaining > 0f ||
                    !string.Equals(target.Character.ZoneId, tile.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                    MathF.Abs(target.Character.Z - thornZ) > FloraCatalog.ThornvineVerticalDelta)
                {
                    continue;
                }

                var dx = target.Character.X - cx;
                var dy = target.Character.Y - cy;
                if (dx * dx + dy * dy > radiusSq)
                {
                    continue;
                }

                // Thorns are Force-flavored pierce — Life users plant the weapon; it does not use Life damage.
                ApplyDamageToPlayerLocked(
                    target,
                    AuraAspects.Force,
                    baseDamage: FloraCatalog.ThornvineBaseDamage,
                    casterCoreDensity: 100f,
                    powerMultiplier: 1f,
                    aspectPotency: 1f,
                    now: now,
                    physicalDamageType: PhysicalDamageTypes.Thrust);
            }
        }
    }

    private void ApplyRayLifeWitherLocked(
        SimulatedPlayer caster,
        PlayerCore casterCore,
        LifeStrikeEffectSpec life,
        LifeGrowthEffectSpec growth,
        float aspectPotency,
        float dirX,
        float dirY,
        float clippedRange,
        WorldTile? hitTile,
        bool hitTerrain,
        float impactX,
        float impactY,
        DateTime now)
    {
        var ch = caster.Character;
        var hitLiving = false;

        foreach (var target in _players.Values)
        {
            if (target.Character.Id == ch.Id ||
                target.RespawnSecondsRemaining > 0f ||
                !string.Equals(target.Character.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(target.Character.Z - ch.Z) > 0.85f)
            {
                continue;
            }

            var toX = target.Character.X - ch.X;
            var toY = target.Character.Y - ch.Y;
            var proj = toX * dirX + toY * dirY;
            if (proj < 0.1f || proj > clippedRange + 0.35f)
            {
                continue;
            }

            var perpX = toX - dirX * proj;
            var perpY = toY - dirY * proj;
            if (perpX * perpX + perpY * perpY > 0.65f * 0.65f)
            {
                continue;
            }

            hitLiving = true;
            target.WitherRemainingSeconds = MathF.Max(target.WitherRemainingSeconds, life.WitherDurationSeconds);
            target.WitherMovePenalty = MathF.Max(target.WitherMovePenalty, life.WitherMovePenalty);
            target.WitherDamageTakenAmp = MathF.Max(target.WitherDamageTakenAmp, life.WitherDamageTakenAmp);

            ApplyDamageToPlayerLocked(
                target,
                AuraAspects.Life,
                baseDamage: 13.72f * life.BaseDamageScale,
                casterCoreDensity: casterCore.CoreDensity,
                powerMultiplier: 1f,
                aspectPotency: aspectPotency,
                now: now);
        }

        // Living flora: nurture (heal / mature) instead of scraping wood.
        if (hitTile is not null && WorldTileTypes.IsLivingFlora(hitTile.TileType))
        {
            TryHealFloraLocked(hitTile, growth.FloraHealAmount);
            hitLiving = true;
        }

        // Life is intentionally weak vs non-living; still allow a soft scrape so the ray feels present.
        if (!hitLiving && hitTile is not null)
        {
            ApplyDamageToTileLocked(
                hitTile,
                AuraAspects.Life,
                baseDamage: 13.72f * life.BaseDamageScale,
                casterCoreDensity: casterCore.CoreDensity,
                powerMultiplier: 1f,
                aspectPotency: aspectPotency,
                caster);
        }
        else if (!hitLiving && hitTerrain)
        {
            ApplyDamageToTerrainVertexLocked(
                ch.ZoneId,
                (int)MathF.Round(impactX),
                (int)MathF.Round(impactY),
                AuraAspects.Life,
                baseDamage: 13.72f * life.BaseDamageScale,
                casterCoreDensity: casterCore.CoreDensity,
                powerMultiplier: 1f,
                aspectPotency: aspectPotency);
        }
    }

    private float SpawnPhantomHandsLocked(SimulatedPlayer player, float power, float coreDensity)
    {
        var ch = player.Character;
        // Replace any existing Phantom Hands owned by this character.
        foreach (var existing in _worldContainers.Values.ToList())
        {
            if (existing.OwnerCharacterId == ch.Id &&
                string.Equals(existing.HaulerProfile, HaulerMobilityProfiles.PhantomHands, StringComparison.OrdinalIgnoreCase))
            {
                ExpireHaulerLocked(existing, dumpCargo: true);
            }
        }

        var defaults = ContainerTypes.GetDefaults(ContainerTypes.PackAnimal);
        var id = Guid.NewGuid();
        var duration = MadraDensityRules.ScaleDurationSeconds(
            TechniqueEffectCatalog.PhantomHandsDurationSeconds,
            coreDensity);
        var capacityScale = Math.Clamp(0.85f + 0.25f * power, 0.85f, 1.35f);
        var hands = new InventoryContainer
        {
            Id = id,
            OwnerCharacterId = ch.Id,
            ContainerType = ContainerTypes.PackAnimal,
            Name = "Phantom Hands",
            MaxSlots = defaults.MaxSlots,
            MaxWeight = MathF.Round(defaults.MaxWeight * capacityScale, 0),
            MaxItemBulk = defaults.MaxItemBulk,
            IsStealable = true,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = true,
            HaulerProfile = HaulerMobilityProfiles.PhantomHands,
            ExpiresAtUtc = DateTime.UtcNow.AddSeconds(duration),
            ZoneId = ch.ZoneId,
            X = MathF.Round(ch.X - player.FacingX * 1.2f, 2),
            Y = MathF.Round(ch.Y - player.FacingY * 1.2f, 2),
            Z = ch.Z,
            UpdatedAt = DateTime.UtcNow
        };

        _worldContainers[id] = hands;
        _dirtyContainerIds.Add(id);
        return duration;
    }

    private void StepExpiringHaulersLocked(DateTime now)
    {
        List<InventoryContainer>? expired = null;
        foreach (var container in _worldContainers.Values)
        {
            if (container.ExpiresAtUtc is DateTime expiry && expiry <= now)
            {
                expired ??= new List<InventoryContainer>();
                expired.Add(container);
            }
        }

        if (expired is null)
        {
            return;
        }

        foreach (var container in expired)
        {
            ExpireHaulerLocked(container, dumpCargo: true);
        }
    }

    private void ExpireHaulerLocked(InventoryContainer container, bool dumpCargo)
    {
        if (dumpCargo && container.Items.Count > 0 && !string.IsNullOrWhiteSpace(container.ZoneId))
        {
            foreach (var item in container.Items.ToList())
            {
                SpawnGroundStackLocked(
                    container.ZoneId!,
                    container.X,
                    container.Y,
                    container.Z,
                    item.ItemDefinitionId,
                    item.Quantity);
            }

            container.Items.Clear();
        }

        _worldContainers.Remove(container.Id);
        _dirtyContainerIds.Remove(container.Id);
        _pendingDeletedContainerIds.Add(container.Id);
        if (ContainerTypes.IsGroundItem(container.ContainerType))
        {
            _auraField.RemoveSource(container.Id);
        }
    }

    private void ApplyRaySkillDamageLocked(
        SimulatedPlayer caster,
        PlayerCore casterCore,
        string attackAspect,
        float baseDamage,
        float powerMultiplier,
        float aspectPotency,
        float dirX,
        float dirY,
        float clippedRange,
        WorldTile? hitTile,
        bool hitTerrain,
        float impactX,
        float impactY,
        DateTime now,
        string? physicalDamageType = null)
    {
        var ch = caster.Character;

        // 1. Check enemy players intersected by the ray (within 0.65 horizontal radius and 0.85 Z band)
        foreach (var target in _players.Values)
        {
            if (target.Character.Id == ch.Id ||
                target.RespawnSecondsRemaining > 0f ||
                !string.Equals(target.Character.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(target.Character.Z - ch.Z) > 0.85f)
            {
                continue;
            }

            var toX = target.Character.X - ch.X;
            var toY = target.Character.Y - ch.Y;
            var proj = toX * dirX + toY * dirY;
            if (proj < 0.1f || proj > clippedRange + 0.35f)
            {
                continue;
            }

            var perpX = toX - dirX * proj;
            var perpY = toY - dirY * proj;
            if (perpX * perpX + perpY * perpY <= 0.65f * 0.65f)
            {
                ApplyDamageToPlayerLocked(
                    target,
                    attackAspect,
                    baseDamage,
                    casterCore.CoreDensity,
                    powerMultiplier,
                    aspectPotency,
                    now,
                    physicalDamageType);
            }
        }

        ApplyDamageToNpcsAlongRayLocked(
            caster,
            casterCore,
            attackAspect,
            baseDamage,
            powerMultiplier,
            aspectPotency,
            dirX,
            dirY,
            clippedRange,
            now,
            physicalDamageType);

        // 2. If the ray struck a solid wall, damage/shatter that wall (Fire shreds WoodWall, Earth/Force shatter StoneWall!)
        if (hitTile is not null)
        {
            ApplyDamageToTileLocked(
                hitTile,
                attackAspect,
                baseDamage,
                casterCore.CoreDensity,
                powerMultiplier,
                aspectPotency,
                caster);
            return;
        }

        // 3. If the ray struck a hillside OR ended on open ground (Earth/Force/Water beams gouge the earth!)
        if (hitTerrain ||
            string.Equals(attackAspect, AuraAspects.Earth, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(attackAspect, AuraAspects.Force, StringComparison.OrdinalIgnoreCase))
        {
            var vx = (int)MathF.Round(impactX);
            var vy = (int)MathF.Round(impactY);
            ApplyDamageToTerrainVertexLocked(
                ch.ZoneId,
                vx,
                vy,
                attackAspect,
                baseDamage,
                casterCore.CoreDensity,
                powerMultiplier,
                aspectPotency);
        }
    }

    private void ApplyWorldFieldSurfaceQuenchLocked(ActiveWorldFieldEffect field, float dt)
    {
        if (dt <= 0f)
        {
            return;
        }

        // Only burns (and similarly aspected damaging fields) care about fuel vs resist surfaces.
        if (!string.Equals(field.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var material = ResolveSurfaceMaterialLocked(field.ZoneId, field.X, field.Y, field.Z);
        var (mult, _) = CombatRules.EvaluateElementalMultiplier(
            field.Aspect,
            material,
            defenderCoreAspect: null,
            weaknessMultiplierScale: _tuning.WeaknessMultiplierScale);

        if (mult <= WorldFieldEffectCatalog.ResistQuenchThreshold)
        {
            // Stronger resist → faster quench (Fire×Stone ≈ 0.65 → ~0.35 resist strength).
            var resistStrength = Math.Clamp(1f - mult, 0.05f, 0.9f);
            field.Intensity = MathF.Max(
                0f,
                field.Intensity - WorldFieldEffectCatalog.ResistIntensityDrainPerSecond * resistStrength * dt);
            field.AgeSeconds += WorldFieldEffectCatalog.ResistAgeAcceleration * resistStrength * dt;
        }
        else if (mult >= WorldFieldEffectCatalog.FuelMultiplierThreshold)
        {
            // Fuel (Fire on wood): age more slowly so the burn lasts.
            var fuel = Math.Clamp(mult - 1f, 0.1f, 1.5f);
            var slow = Math.Clamp(
                1f - WorldFieldEffectCatalog.FuelAgeSlowdown * Math.Clamp(fuel / 1.2f, 0f, 1f),
                0.35f,
                1f);
            // We already added dt to AgeSeconds before this call — claw back the fuel portion.
            field.AgeSeconds -= dt * (1f - slow);
            field.AgeSeconds = MathF.Max(0f, field.AgeSeconds);
        }
    }

    private DamageTargetMaterial ResolveSurfaceMaterialLocked(string zoneId, float x, float y, float z)
    {
        // Prefer a prop/structure underfoot; otherwise treat bare ground as Terrain (Fire-resistant dirt).
        var tiles = _worldMap.GetTilesInRadius(zoneId, x, y, z, 0.85f);
        WorldTile? best = null;
        var bestDistSq = float.MaxValue;
        foreach (var tile in tiles)
        {
            if (!WorldTileTypes.IsNaturalProp(tile.TileType) &&
                !WorldTileTypes.BlocksMovement(tile.TileType) &&
                !WorldTileTypes.IsFloor(tile.TileType))
            {
                continue;
            }

            var dx = (tile.TileX + 0.5f) - x;
            var dy = (tile.TileY + 0.5f) - y;
            var distSq = dx * dx + dy * dy;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = tile;
            }
        }

        return best is null
            ? DamageTargetMaterial.Terrain
            : CombatRules.GetTileMaterial(best.TileType);
    }

    private void ApplyAreaSkillDamageLocked(
        Guid casterCharacterId,
        string zoneId,
        float centerX,
        float centerY,
        float centerZ,
        float radius,
        string attackAspect,
        float baseDamage,
        float casterCoreDensity,
        float powerMultiplier,
        float aspectPotency,
        bool damageTerrain,
        DateTime now,
        bool damageCaster = false,
        string? physicalDamageType = null)
    {
        var radiusSq = radius * radius;

        // 1. Damage players inside the area (environment hazards may include the creator).
        foreach (var target in _players.Values)
        {
            if ((!damageCaster && target.Character.Id == casterCharacterId) ||
                target.RespawnSecondsRemaining > 0f ||
                !string.Equals(target.Character.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(target.Character.Z - centerZ) > 0.95f)
            {
                continue;
            }

            var dx = target.Character.X - centerX;
            var dy = target.Character.Y - centerY;
            if (dx * dx + dy * dy <= radiusSq)
            {
                ApplyDamageToPlayerLocked(
                    target,
                    attackAspect,
                    baseDamage,
                    casterCoreDensity,
                    powerMultiplier,
                    aspectPotency,
                    now,
                    physicalDamageType);
            }
        }

        SimulatedPlayer? npcCaster = null;
        foreach (var p in _players.Values)
        {
            if (p.Character.Id == casterCharacterId)
            {
                npcCaster = p;
                break;
            }
        }

        ApplyDamageToNpcsInAreaLocked(
            casterCharacterId,
            zoneId,
            centerX,
            centerY,
            centerZ,
            radius,
            attackAspect,
            baseDamage,
            casterCoreDensity,
            powerMultiplier,
            aspectPotency,
            now,
            physicalDamageType,
            npcCaster);

        // 2. Damage nearby walls/railings/floors inside the area (capped per pulse so huge domains don't spam events)
        var nearbyTiles = _worldMap.GetTilesInRadius(zoneId, centerX, centerY, centerZ, MathF.Min(radius, 4.5f));
        SimulatedPlayer? areaStriker = null;
        foreach (var p in _players.Values)
        {
            if (p.Character.Id == casterCharacterId)
            {
                areaStriker = p;
                break;
            }
        }

        var tileHits = 0;
        foreach (var tile in nearbyTiles)
        {
            // Prioritize vertical structures first, or floors when Earth/Fire/Force hits hard
            if (!WorldTileTypes.BlocksMovement(tile.TileType) &&
                !WorldTileTypes.IsNaturalProp(tile.TileType) &&
                !string.Equals(attackAspect, AuraAspects.Earth, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(attackAspect, AuraAspects.Fire, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(attackAspect, AuraAspects.Force, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ApplyDamageToTileLocked(
                tile,
                attackAspect,
                baseDamage * 0.75f,
                casterCoreDensity,
                powerMultiplier,
                aspectPotency,
                areaStriker);
            if (++tileHits >= 8)
            {
                break;
            }
        }

        // 3. Damage ground terrain at the epicenter when terrain-cratering abilities trigger
        if (damageTerrain)
        {
            var vx = (int)MathF.Round(centerX);
            var vy = (int)MathF.Round(centerY);
            ApplyDamageToTerrainVertexLocked(
                zoneId,
                vx,
                vy,
                attackAspect,
                baseDamage * 0.85f,
                casterCoreDensity,
                powerMultiplier,
                aspectPotency);
        }
    }

    private void ApplyDamageToPlayerLocked(
        SimulatedPlayer target,
        string attackAspect,
        float baseDamage,
        float casterCoreDensity,
        float powerMultiplier,
        float aspectPotency,
        DateTime now,
        string? physicalDamageType = null)
    {
        var ch = target.Character;
        var defCore = ch.EnsureActiveCore();
        var defAspect = defCore.GetDominantAspect();
        var defStats = PlayerStatRules.Resolve(ch, _tuning);

        // Explicit Enforcer mitigation + nearby own Forged Shield reduce incoming damage.
        float mitigation = 0f;
        if (target.ActiveEnforcer is { RemainingSeconds: > 0f } enf)
        {
            mitigation += Math.Clamp(enf.DamageMitigation > 0.01f ? enf.DamageMitigation : 0f, 0f, 0.50f);
            // Legacy FullBody fallback if an older buff lacks DamageMitigation.
            if (enf.DamageMitigation <= 0.01f &&
                string.Equals(enf.Target, EnforcerTargets.FullBody, StringComparison.OrdinalIgnoreCase))
            {
                mitigation += Math.Clamp(enf.StrainReduction, 0.15f, 0.40f);
            }
        }
        foreach (var shield in _forgedConstructs)
        {
            if (shield.OwnerCharacterId == ch.Id &&
                string.Equals(shield.Shape, ForgerShapes.Shield, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(shield.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                var d2 = (shield.X - ch.X) * (shield.X - ch.X) + (shield.Y - ch.Y) * (shield.Y - ch.Y);
                if (d2 <= (shield.Radius + 1.5f) * (shield.Radius + 1.5f))
                {
                    mitigation += 0.25f;
                    break;
                }
            }
        }

        // Life overheal fragility + Wither amplify incoming damage (negative mitigation).
        if (target.VitalOverflow > 0.5f)
        {
            mitigation -= Math.Clamp(0.08f + target.VitalOverflow / 80f, 0.08f, 0.22f);
        }

        if (target.WitherRemainingSeconds > 0f)
        {
            mitigation -= Math.Clamp(target.WitherDamageTakenAmp, 0.05f, 0.35f);
        }

        var physicalResist = PlayerStatRules.ResolvePhysicalResistMitigation(defStats, physicalDamageType);

        var (damage, effTag) = CombatRules.ComputeDamage(
            baseDamage,
            casterCoreDensity,
            powerMultiplier,
            aspectPotency,
            attackAspect,
            DamageTargetMaterial.Player,
            defAspect,
            mitigation,
            _tuning,
            physicalDamageType,
            physicalResist);

        ch.Health = MathF.Max(0f, MathF.Round(ch.Health - damage, 1));
        ch.LastSeenAt = now;
        target.SecondsSinceDamaged = 0f;
        target.IsDirtyForPersistence = true;

        var tag = effTag;
        if (ch.Health <= 0.01f)
        {
            target.RespawnSecondsRemaining = _tuning.PlayerRespawnDelaySeconds;
            target.ActiveAction = CoreAction.None;
            target.Input = MovementInput.Zero;
            tag = "KO!";
        }

        EmitDamageEventLocked(ch.ZoneId, ch.X, ch.Y, ch.Z + 0.5f, damage, attackAspect, "Player", tag);
    }

    private void ApplyDamageToTileLocked(
        WorldTile tile,
        string attackAspect,
        float baseDamage,
        float casterCoreDensity,
        float powerMultiplier,
        float aspectPotency,
        SimulatedPlayer? striker = null)
    {
        var material = CombatRules.GetTileMaterial(tile.TileType);
        var (damage, effTag) = CombatRules.ComputeDamage(
            baseDamage,
            casterCoreDensity,
            powerMultiplier,
            aspectPotency,
            attackAspect,
            material,
            tuning: _tuning);

        if (!_worldMap.DamageTile(tile.ZoneId, tile.TileX, tile.TileY, tile.Z, damage, out var affected, out var destroyed))
        {
            return;
        }

        RegisterHomeVandalismLocked(striker, tile, destroyed);

        if (destroyed)
        {
            _dirtyDeletedTiles.Add((tile.ZoneId, tile.TileX, tile.TileY, tile.Z));
            QueueTileDeleteLocked(tile.ZoneId, tile.TileX, tile.TileY, tile.Z);
            if (affected is not null)
            {
                SpawnDestructionLootLocked(affected, attackAspect, striker);
            }
        }
        else if (affected is not null)
        {
            _dirtyUpsertedTiles.Add(affected);
            QueueTileUpsertLocked(affected);
        }

        var tag = destroyed ? "BROKEN!" : effTag;
        EmitDamageEventLocked(
            tile.ZoneId,
            tile.TileX + 0.5f,
            tile.TileY + 0.5f,
            tile.Z + 0.45f,
            damage,
            attackAspect,
            material.ToString(),
            tag);
    }

    private void ApplyDamageToTerrainVertexLocked(
        string zoneId,
        int vx,
        int vy,
        string attackAspect,
        float baseDamage,
        float casterCoreDensity,
        float powerMultiplier,
        float aspectPotency)
    {
        var (damage, effTag) = CombatRules.ComputeDamage(
            baseDamage,
            casterCoreDensity,
            powerMultiplier,
            aspectPotency,
            attackAspect,
            DamageTargetMaterial.Terrain,
            tuning: _tuning);

        // Impact coords are global; terrain vertices remain zone-local in storage.
        var localVx = vx;
        var localVy = vy;
        if (_chunkWorld.TryGetPlacement(zoneId, out var placement))
        {
            localVx = (int)MathF.Round(placement.ToLocalX(vx));
            localVy = (int)MathF.Round(placement.ToLocalY(vy));
        }

        var (_, crateredVertex, cratered) = _worldMap.DamageTerrainVertex(zoneId, localVx, localVy, damage);
        var surfaceZ = _worldMap.GetTerrainVertexZ(zoneId, localVx, localVy);

        if (cratered && crateredVertex is not null)
        {
            _dirtyTerrainVertices.Add(crateredVertex);
            _worldGeometryVersion++;
            // Smoothly settle any player standing right on the newly cratered patch!
            foreach (var p in _players.Values)
            {
                if (string.Equals(p.Character.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) &&
                    MathF.Abs(p.Character.X - vx) <= 1.5f &&
                    MathF.Abs(p.Character.Y - vy) <= 1.5f)
                {
                    if (!_worldMap.TryFindSupportZGlobal(p.Character.X, p.Character.Y, p.Character.Z, out var adj))
                    {
                        adj = _worldMap.GetTerrainHeightGlobal(p.Character.X, p.Character.Y);
                    }
                    p.Character.Z = MathF.Round(adj, 3);
                    p.IsDirtyForPersistence = true;
                }
            }
        }

        EmitDamageEventLocked(zoneId, vx, vy, surfaceZ + 0.25f, damage, attackAspect, "Terrain", cratered ? "CRATER!" : effTag);
    }

    /// <summary>
    /// Spawns a short-lived melee swing VFX (Slash/Thrust/Smash style) so clients can animate weapon attacks.
    /// </summary>
    private void EmitMeleeSwingEffectLocked(
        SimulatedPlayer player,
        string aspect,
        string physicalType,
        float dirX,
        float dirY,
        float range)
    {
        var ch = player.Character;
        var style = PhysicalDamageTypes.MeleeSwingStyle(physicalType);
        var swingAspect = AuraAspects.IsValid(aspect) ? AuraAspects.Normalize(aspect) : AuraAspects.Sword;
        _activeEffects.Add(new ActiveStrikerEffect(
            EffectId: Guid.NewGuid(),
            OwnerCharacterId: ch.Id,
            ZoneId: ch.ZoneId,
            Chunk: player.CurrentChunk,
            Aspect: swingAspect,
            Style: style,
            OriginX: ch.X,
            OriginY: ch.Y,
            OriginZ: ch.Z,
            DirX: dirX,
            DirY: dirY,
            Range: MathF.Round(MathF.Max(0.75f, range), 2),
            DurationSeconds: MeleeSwingEffectDurationSeconds));
    }

    private void EmitDamageEventLocked(
        string zoneId,
        float x,
        float y,
        float z,
        float amount,
        string aspect,
        string targetKind,
        string tag)
    {
        if (_damageEvents.Count >= 64)
        {
            _damageEvents.RemoveAt(0);
        }
        _damageEvents.Add(new ActiveDamageEvent(
            EventId: Guid.NewGuid(),
            ZoneId: zoneId,
            Chunk: ChunkCoord.FromPosition(x, y),
            X: MathF.Round(x, 2),
            Y: MathF.Round(y, 2),
            Z: MathF.Round(z, 2),
            Amount: MathF.Round(amount, 1),
            Aspect: aspect,
            TargetKind: targetKind,
            Tag: tag,
            DurationSeconds: 0.95f));
    }

    private static float GetEnforcerStrainMultiplier(SimulatedPlayer player) =>
        player.ActiveEnforcer is { RemainingSeconds: > 0f } e
            ? Math.Clamp(1f - e.StrainReduction, 0.45f, 1.0f)
            : 1.0f;

    private static IReadOnlyList<string> GetOwnedCoreAspects(PlayerCore core)
    {
        var mix = CoreAspectMix.Parse(core.AspectCompositionJson);
        var owned = mix
            .Where(kv => kv.Value >= 0.15f)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => kv.Key)
            .ToList();

        if (owned.Count == 0)
        {
            owned.Add(core.GetDominantAspect());
        }

        return owned;
    }

    private bool HasCompatibleRulerAuraLocked(SimulatedPlayer player, string? explicitAspect = null)
    {
        var ch = player.Character;
        var core = ch.EnsureActiveCore();
        var ambient = _auraField.SampleAt(ch.ZoneId, ch.X, ch.Y, GetAuraRelativeZ(ch));
        if (ambient.Amount <= VitalAuraField.MinUsableAmount || ambient.Density < VitalAuraField.MinVisibleDensity)
        {
            return false;
        }

        // If weaving an active Ruler path with a resolved aspect (e.g. Sword on a Fire/Sword core),
        // strictly require that resolved aspect's Vital Aura!
        var targetAspect = !string.IsNullOrWhiteSpace(explicitAspect)
            ? explicitAspect
            : player.Weaver.CurrentAnalysis is { IsValid: true, RequiresAmbientAura: true } analysis &&
              AuraAspects.IsValid(analysis.ResolvedAspect)
                ? analysis.ResolvedAspect
                : null;

        if (!string.IsNullOrWhiteSpace(targetAspect))
        {
            var required = AuraAspects.Normalize(targetAspect);
            // Pure Madra has no matching world Vital Aura, so Pure cannot invoke Ruler domains.
            if (string.Equals(required, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Ruler strictly requires exact matching ambient Vital Aura (primary or secondary in mixed fields)!
            return string.Equals(ambient.Aspect, required, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ambient.SecondaryAspect, required, StringComparison.OrdinalIgnoreCase);
        }

        // Fallback when no specific aspect is resolved yet: at least one elemental aspect (>= 15%) in the core must match.
        var coreMix = CoreAspectMix.Parse(core.AspectCompositionJson);
        foreach (var (coreAspect, weight) in coreMix)
        {
            if (weight < 0.15f || string.Equals(coreAspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(ambient.Aspect, coreAspect, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ambient.SecondaryAspect, coreAspect, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void CompleteAndBindWeaveLocked(SimulatedPlayer player, DateTime now)
    {
        var analysis = player.Weaver.CurrentAnalysis;
        if (analysis is null || !analysis.IsValid)
        {
            return;
        }

        var ch = player.Character;
        var core = ch.EnsureActiveCore();
        var coreMix = CoreAspectMix.Parse(core.AspectCompositionJson);
        var aspect = AuraAspects.IsValid(analysis.ResolvedAspect) &&
                     (CoreAspectMix.GetWeight(coreMix, analysis.ResolvedAspect) >= 0.15f ||
                      string.Equals(analysis.ResolvedAspect, core.GetDominantAspect(), StringComparison.OrdinalIgnoreCase))
            ? AuraAspects.Normalize(analysis.ResolvedAspect)
            : core.GetDominantAspect();

        if (string.Equals(analysis.TechniqueType, TechniqueTypes.Ruler, StringComparison.OrdinalIgnoreCase))
        {
            var ambient = _auraField.SampleAt(ch.ZoneId, ch.X, ch.Y, GetAuraRelativeZ(ch));
            if (!string.Equals(ambient.Aspect, aspect, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ambient.SecondaryAspect, aspect, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(ambient.Aspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase) &&
                    CoreAspectMix.GetWeight(coreMix, ambient.Aspect) >= 0.15f)
                {
                    aspect = ambient.Aspect;
                }
                else if (!string.IsNullOrWhiteSpace(ambient.SecondaryAspect) &&
                         CoreAspectMix.GetWeight(coreMix, ambient.SecondaryAspect) >= 0.15f)
                {
                    aspect = ambient.SecondaryAspect;
                }
            }
        }
        var weaveQuality = player.Weaver.ConsumeCompletedWeaveQuality();
        var finalResonance = MathF.Round(Math.Clamp(analysis.ResonanceFit * (0.75f + 0.25f * weaveQuality), 50f, 100f), 1);
        var pathJson = PlayerTechnique.SerializePath(player.Weaver.DrawnPath);
        var name = !string.IsNullOrWhiteSpace(player.PendingCustomTechniqueName)
            ? player.PendingCustomTechniqueName!
            : analysis.SuggestedName;

        // If this core already has a bound technique with this name, deepen its Binding Mastery & improve Resonance!
        var coreTechs = ch.Techniques.Where(t => t.CoreId == core.Id).OrderBy(t => t.SlotIndex).ToList();
        var existing = coreTechs.FirstOrDefault(t =>
            string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.TechniqueType = analysis.TechniqueType;
            existing.Aspect = aspect;
            existing.EnforcerTarget = analysis.EnforcerTarget;
            existing.ForgerShape = analysis.ForgerShape;
            existing.PathPointsJson = pathJson;
            existing.ResonanceScore = MathF.Max(existing.ResonanceScore, finalResonance);
            var masteryBefore = existing.BindingMastery;
            existing.BindingMastery = MathF.Min(100f, MathF.Round(existing.BindingMastery + 12f * weaveQuality, 1));
            existing.MadraCost = analysis.EstimatedMadraCost;
            existing.StrainCost = analysis.EstimatedStrainCost;
            existing.PowerMultiplier = analysis.PowerMultiplier;
            if (masteryBefore < 99.95f && existing.BindingMastery >= 99.95f)
            {
                EnqueueCelebrationLocked(
                    player,
                    "TechniqueMastery",
                    $"{existing.Name} Mastered!",
                    $"Your spirit has fully bound {existing.Name}.");
            }

            GrantSkillXpLocked(player, SkillActionKinds.WeaveTechnique, difficultyScale: 0.75f + weaveQuality);
        }
        else
        {
            if (coreTechs.Count >= MaxTechniquesPerCharacter)
            {
                ch.Techniques.Remove(coreTechs[^1]);
                coreTechs.RemoveAt(coreTechs.Count - 1);
            }

            ch.Techniques.Add(new PlayerTechnique
            {
                Id = Guid.NewGuid(),
                CharacterId = ch.Id,
                CoreId = core.Id,
                SlotIndex = coreTechs.Count,
                Name = name.Length > 64 ? name[..64] : name,
                TechniqueType = analysis.TechniqueType,
                Aspect = aspect,
                EnforcerTarget = analysis.EnforcerTarget,
                ForgerShape = analysis.ForgerShape,
                PathPointsJson = pathJson,
                ResonanceScore = finalResonance,
                BindingMastery = MathF.Round(10f + weaveQuality * 10f, 1),
                MadraCost = analysis.EstimatedMadraCost,
                StrainCost = analysis.EstimatedStrainCost,
                PowerMultiplier = analysis.PowerMultiplier,
                CreatedAt = now
            });
            GrantSkillXpLocked(player, SkillActionKinds.WeaveTechnique, difficultyScale: 0.75f + weaveQuality);
        }

        ch.LastSeenAt = now;
        player.IsDirtyForPersistence = true;
    }

    private WorldStateSnapshot BuildSnapshotLocked(
        SimulatedPlayer viewer,
        long tick,
        bool forceStaticGeometry,
        int netSendStride)
    {
        var ruleSet = _stageRules.Resolve(viewer.Character.Stage);
        var nearbyConnections = _spatialGrid.GetNearbyConnections(
            viewer.CurrentChunk,
            ruleSet.PerceptionChunkRadius);

        var entities = new List<WorldEntitySnapshot>(nearbyConnections.Count);
        foreach (var connId in nearbyConnections)
        {
            if (!_players.TryGetValue(connId, out var other))
            {
                continue;
            }

            var visibleAction = other.Circulator.IsManualActive && other.Circulator.FlowQuality >= 0.12f
                ? (string.Equals(other.Circulator.DetectedPattern, "Focus", StringComparison.OrdinalIgnoreCase) ? "Focus" : "Cycle")
                : other.ActiveAction.ToString();

            entities.Add(new WorldEntitySnapshot(
                CharacterId: other.Character.Id,
                Name: other.Character.Name,
                Stage: other.Character.Stage,
                ZoneId: other.Character.ZoneId,
                X: other.Character.X,
                Y: other.Character.Y,
                Z: other.Character.Z,
                FacingX: other.FacingX,
                FacingY: other.FacingY,
                ChunkX: other.CurrentChunk.X,
                ChunkY: other.CurrentChunk.Y,
                ActiveAction: visibleAction,
                IsBurned: other.BurnSecondsRemaining > 0f,
                ActiveEnforcerTarget: other.ActiveEnforcer is { RemainingSeconds: > 0f } ? other.ActiveEnforcer.Target : null,
                ActiveEnforcerAspect: other.ActiveEnforcer is { RemainingSeconds: > 0f } ? other.ActiveEnforcer.Aspect : null,
                Health: MathF.Round(other.Character.Health, 1),
                MaxHealth: MathF.Round(other.Character.MaxHealth, 1)));
        }

        var ch = viewer.Character;
        var activeCore = ch.EnsureActiveCore();
        var activeMix = CoreAspectMix.Parse(activeCore.AspectCompositionJson);
        var dominantAspect = CoreAspectMix.GetDominantAspect(activeMix);
        var aspectSummary = CoreAspectMix.FormatSummary(activeMix);
        var trait = AuraAspects.GetTrait(dominantAspect);
        var negativeFloor = -activeCore.MadraMax * activeCore.UnderchargeLimitRatio;
        var (_, stageCeiling) = CoreDensityScale.GetStageRange(ch.Stage);
        var stageProgressPct = CoreDensityScale.GetStageProgressPercent(ch.Stage, activeCore.CoreDensity);

        var canBreakthrough =
            string.Equals(ch.Stage, "Foundation", StringComparison.OrdinalIgnoreCase) &&
            activeCore.CoreDensity >= CoreDensityScale.CopperBreakpoint;
        var canFocus =
            viewer.BurnSecondsRemaining <= 0f &&
            activeCore.MadraCurrent > 0.05f &&
            activeCore.CoreDensity < stageCeiling;
        var basicStrikerCost = MadraDensityRules.ResolveDisplayMadraCost(
            StrikerMadraCost,
            activeCore.CoreDensity,
            masteryCostMultiplier: 1f,
            tuningCostMultiplier: _tuning.SkillMadraCostMultiplier,
            skillCostMultiplier: 1f);
        var canCastStriker =
            viewer.BurnSecondsRemaining <= 0f &&
            viewer.StrikerCooldownRemaining <= 0f &&
            activeCore.MadraCurrent - basicStrikerCost >= negativeFloor;
        var canSplitCore =
            viewer.BurnSecondsRemaining <= 0f &&
            CanStageSplitCore(ch.Stage) &&
            ch.Cores.Count < MaxCoresPerCharacter &&
            activeCore.MadraMax >= MinMadraMaxToSplit;

        var coreSummaries = ch.Cores
            .OrderBy(c => c.CoreIndex)
            .Select(c =>
            {
                var mix = CoreAspectMix.Parse(c.AspectCompositionJson);
                return new PlayerCoreSummarySnapshot(
                    CoreId: c.Id,
                    CoreIndex: c.CoreIndex,
                    Name: c.Name,
                    DominantAspect: CoreAspectMix.GetDominantAspect(mix),
                    AspectSummary: CoreAspectMix.FormatSummary(mix),
                    MadraCurrent: MathF.Round(c.MadraCurrent, 1),
                    MadraMax: MathF.Round(c.MadraMax, 1),
                    CoreDensity: MathF.Round(c.CoreDensity, 1),
                    CoreDensityStagePercent: MathF.Round(CoreDensityScale.GetStageProgressPercent(ch.Stage, c.CoreDensity), 1),
                    MadraRegenRate: MathF.Round(c.MadraRegenRate, 2),
                    ActiveCyclingTechnique: c.ActiveCyclingTechnique,
                    IsActive: c.Id == activeCore.Id);
            })
            .ToArray();

        // Show ONLY techniques bound to the currently active core (switching split cores swaps your bound skills!).
        var casterStatsForCost = PlayerStatRules.Resolve(ch, _tuning);
        var techniqueSummaries = ch.Techniques
            .Where(t => t.CoreId == activeCore.Id)
            .OrderBy(t => t.SlotIndex)
            .Select(t =>
            {
                var masteryFrac = Math.Clamp(t.BindingMastery / 100f, 0f, 1f);
                var displayCost = MadraDensityRules.ResolveDisplayMadraCost(
                    t.MadraCost,
                    activeCore.CoreDensity,
                    masteryCostMultiplier: 1f - 0.20f * masteryFrac,
                    tuningCostMultiplier: _tuning.SkillMadraCostMultiplier,
                    skillCostMultiplier: PlayerStatRules.ResolveMadraCostSkillMultiplier(casterStatsForCost));
                return new PlayerTechniqueSummarySnapshot(
                    Id: t.Id,
                    CoreId: t.CoreId,
                    SlotIndex: t.SlotIndex,
                    Name: t.Name,
                    TechniqueType: t.TechniqueType,
                    Aspect: t.Aspect,
                    EnforcerTarget: t.EnforcerTarget,
                    ForgerShape: t.ForgerShape,
                    PathPointsJson: t.PathPointsJson,
                    ResonanceScore: MathF.Round(t.ResonanceScore, 1),
                    BindingMastery: MathF.Round(t.BindingMastery, 1),
                    MadraCost: MathF.Round(displayCost, 1),
                    StrainCost: MathF.Round(t.StrainCost, 1),
                    PowerMultiplier: MathF.Round(t.PowerMultiplier, 2));
            })
            .ToArray();

        var activeEnforcerSnap = viewer.ActiveEnforcer is { RemainingSeconds: > 0f } enf
            ? new ActiveEnforcerBuffSnapshot(
                Name: enf.Name,
                Aspect: enf.Aspect,
                Target: enf.Target,
                RemainingSeconds: MathF.Round(enf.RemainingSeconds, 1),
                TotalSeconds: enf.TotalSeconds,
                MoveSpeedBonus: MathF.Round(enf.MoveSpeedBonus, 2),
                StrikePowerBonus: MathF.Round(enf.StrikePowerBonus, 2),
                StrainReduction: MathF.Round(enf.StrainReduction, 2),
                DamageMitigation: MathF.Round(enf.DamageMitigation, 2),
                CarryEncumbranceRelief: MathF.Round(enf.CarryEncumbranceRelief, 2),
                HealPerSecond: MathF.Round(enf.HealPerSecond, 2),
                VitalOverflow: MathF.Round(viewer.VitalOverflow, 1))
            : null;

        var rulerAuraOk = HasCompatibleRulerAuraLocked(viewer);

        var selfCore = new PlayerCoreSnapshot(
            CoreAspect: dominantAspect,
            AspectSummary: aspectSummary,
            AspectPotency: MathF.Round(CoreAspectMix.GetAspectPotency(activeMix) * 100f, 0),
            AttunementAspect: ch.AttunementAspect,
            AttunementProgress: MathF.Round(ch.AttunementProgress, 1),
            MadraCurrent: MathF.Round(activeCore.MadraCurrent, 1),
            MadraMax: MathF.Round(activeCore.MadraMax, 1),
            OverfillMax: MathF.Round(activeCore.MadraMax * activeCore.OverchargeLimitRatio, 1),
            NegativeMadraFloor: MathF.Round(negativeFloor, 1),
            CoreSwingThreshold: MathF.Round(activeCore.CoreSwingThreshold, 2),
            OverchargeGrowthEfficiency: MathF.Round(GetFatigueEfficiency(activeCore.OverchargeFatigue) * 100f, 0),
            UnderchargeGrowthEfficiency: MathF.Round(GetFatigueEfficiency(activeCore.UnderchargeFatigue) * 100f, 0),
            CoreDensity: MathF.Round(activeCore.CoreDensity, 1),
            CoreDensityStagePercent: MathF.Round(stageProgressPct, 1),
            CoreDensityTier: MathF.Round(CoreDensityScale.ToDensityRating(activeCore.CoreDensity), 2),
            MadraRegenRate: MathF.Round(activeCore.MadraRegenRate, 3),
            ChannelStrain: MathF.Round(ch.ChannelHeat, 1),
            IsBurned: viewer.BurnSecondsRemaining > 0f,
            CanFocus: canFocus,
            CanBreakthrough: canBreakthrough,
            CanCastStriker: canCastStriker,
            CanSplitCore: canSplitCore,
            CoreSplitRetentionRatio: MathF.Round(ch.CoreSplitRetentionRatio, 2),
            CoreSwitchStrainCost: MathF.Round(ch.CoreSwitchStrainCost, 1),
            StrikerLabel: trait.StrikerLabel,
            ActiveAction: viewer.ActiveAction.ToString(),
            ActiveCyclingTechnique: activeCore.ActiveCyclingTechnique,
            TargetPurifyAspect: activeCore.TargetPurifyAspect,
            TargetAspectRatioJson: activeCore.TargetAspectRatioJson,
            TargetAspectRatioSummary: activeCore.GetTargetRatioSummary(),
            AuraResonanceStatus: viewer.AuraResonanceStatus,
            PerceivedAmbientAspect: viewer.LastAmbientAmount > VitalAuraField.MinUsableAmount ? viewer.LastAmbientAspect : null,
            PerceivedAmbientSecondaryAspect: viewer.LastAmbientAmount > VitalAuraField.MinUsableAmount ? viewer.LastAmbientSecondaryAspect : null,
            PerceivedAmbientDensity: MathF.Round(viewer.LastAmbientDensity, 2),
            PerceivedAmbientAmount: MathF.Round(viewer.LastAmbientAmount, 1),
            ActiveCoreId: activeCore.Id,
            ActiveCoreName: activeCore.Name,
            Cores: coreSummaries,
            CyclingFlow: viewer.Circulator.ToSnapshot(),
            TechniqueWeave: viewer.Weaver.ToSnapshot(rulerAuraOk),
            Techniques: techniqueSummaries,
            ActiveEnforcer: activeEnforcerSnap,
            EquippedActions: BuildEquippedActionSnapshotsLocked(ch.Id),
            ItemActionCooldownRemaining: MathF.Round(viewer.ItemActionCooldownRemaining, 2),
            RepairCastRemaining: viewer.PendingAction is { RemainingSeconds: > 0f }
                ? MathF.Round(viewer.PendingAction.RemainingSeconds, 2)
                : 0f,
            RepairCastTotal: viewer.PendingAction is { RemainingSeconds: > 0f }
                ? MathF.Round(viewer.PendingAction.TotalSeconds, 2)
                : 0f,
            RepairCastLabel: viewer.PendingAction is { RemainingSeconds: > 0f }
                ? viewer.PendingAction.Label
                : null,
            Celebrations: DrainCelebrationsLocked(viewer),
            Hunger: MathF.Round(ch.Hunger, 1),
            MaxHunger: MathF.Round(ch.MaxHunger, 1),
            Thirst: MathF.Round(ch.Thirst, 1),
            MaxThirst: MathF.Round(ch.MaxThirst, 1));

        // Omit unchanged SelfCore on hot packets — madra/regen noise was ~1–2KB every send.
        PlayerCoreSnapshot? selfCorePayload = selfCore;
        var selfCoreFingerprint = FingerprintSelfCore(selfCore);
        if (!forceStaticGeometry
            && viewer.LastSelfCoreFingerprint == selfCoreFingerprint
            && viewer.LastNetSendTick > 0)
        {
            selfCorePayload = null;
        }
        else
        {
            viewer.LastSelfCoreFingerprint = selfCoreFingerprint;
        }

        IReadOnlyList<VitalAuraCell>? auraCells = null;
        if (ruleSet.CanPerceiveVitalAura)
        {
            var auraChunk = viewer.CurrentChunk;
            ZonePlacement? auraPlacement = null;
            if (_chunkWorld.TryGetPlacement(ch.ZoneId, out var placementForAura))
            {
                auraPlacement = placementForAura;
                var localX = placementForAura.ToLocalX(ch.X);
                var localY = placementForAura.ToLocalY(ch.Y);
                auraChunk = ChunkCoord.FromPosition(localX, localY);
            }

            var sampled = _auraField.SampleNeighborhood(
                ch.ZoneId,
                auraChunk,
                ruleSet.PerceptionChunkRadius,
                GetAuraRelativeZ(ch));
            if (auraPlacement is not null)
            {
                var remapped = new List<VitalAuraCell>(sampled.Count);
                foreach (var cell in sampled)
                {
                    remapped.Add(cell with
                    {
                        CenterX = auraPlacement.ToGlobalX(cell.CenterX),
                        CenterY = auraPlacement.ToGlobalY(cell.CenterY)
                    });
                }

                auraCells = remapped;
            }
            else
            {
                auraCells = sampled;
            }
        }

        List<StrikerEffectSnapshot>? visibleEffects = null;
        foreach (var effect in _activeEffects)
        {
            if (string.Equals(effect.ZoneId, ch.ZoneId, StringComparison.Ordinal) &&
                effect.Chunk.IsWithinNeighborhood(viewer.CurrentChunk, ruleSet.PerceptionChunkRadius))
            {
                visibleEffects ??= new List<StrikerEffectSnapshot>();
                visibleEffects.Add(effect.ToSnapshot());
            }
        }

        List<ForgedConstructSnapshot>? visibleConstructs = null;
        foreach (var construct in _forgedConstructs)
        {
            if (string.Equals(construct.ZoneId, ch.ZoneId, StringComparison.Ordinal) &&
                construct.Chunk.IsWithinNeighborhood(viewer.CurrentChunk, ruleSet.PerceptionChunkRadius))
            {
                visibleConstructs ??= new List<ForgedConstructSnapshot>();
                visibleConstructs.Add(construct.ToSnapshot());
            }
        }

        List<RulerZoneSnapshot>? visibleRulerZones = null;
        foreach (var rz in _rulerZones)
        {
            if (string.Equals(rz.ZoneId, ch.ZoneId, StringComparison.Ordinal) &&
                rz.Chunk.IsWithinNeighborhood(viewer.CurrentChunk, ruleSet.PerceptionChunkRadius))
            {
                visibleRulerZones ??= new List<RulerZoneSnapshot>();
                visibleRulerZones.Add(rz.ToSnapshot());
            }
        }

        List<WorldFieldEffectSnapshot>? visibleWorldFields = null;
        foreach (var field in _worldFields)
        {
            if (string.Equals(field.ZoneId, ch.ZoneId, StringComparison.Ordinal) &&
                field.Chunk.IsWithinNeighborhood(viewer.CurrentChunk, ruleSet.PerceptionChunkRadius))
            {
                visibleWorldFields ??= new List<WorldFieldEffectSnapshot>();
                visibleWorldFields.Add(field.ToSnapshot());
            }
        }

        // Full TileStream for chunk moves, forced hub replies, or slow catch-up.
        // Zone membership change alone must NOT force replace — silent edge walks keep buffers.
        // Incremental tile edits (flora/combat/build) go out as dirty patches — never ~1100-tile restreams.
        var catchUpEvery = Math.Max(TickRatePerSecond * 60, 600); // ~60s full sync
        var hardGeometryRefresh = viewer.LastStaticGeometryZoneId is null;
        var neighborhoodChanged = hardGeometryRefresh
            || viewer.LastStaticGeometryChunk != viewer.CurrentChunk;
        var catchUpDue = tick - viewer.LastStaticGeometryTick >= catchUpEvery;
        // Terrain/map-load version bumps still force a full refresh (patches are tiles-only).
        var structuralGeometryDue = viewer.LastStaticGeometryVersion != _worldGeometryVersion
            && tick - viewer.LastStaticGeometryTick >= Math.Max(TickRatePerSecond * MinPassiveGeometryRestreamSeconds, 60);
        var wantFullTileStream =
            forceStaticGeometry || neighborhoodChanged || catchUpDue || structuralGeometryDue;

        IReadOnlyList<WorldTileSnapshot>? visibleTiles = null;
        IReadOnlyList<TerrainVertexSnapshot>? visibleTerrain = null;
        WorldTileStreamInfo? tileStream = null;
        if (viewer.PendingTileChunks.Count > 0 && !neighborhoodChanged && !forceStaticGeometry)
        {
            // Tick-driven hot packets never dequeue tile slices — drips own the bytes.
            // Still allow tiny dirty patches (flora/combat) alongside an in-flight stream.
            visibleTiles = TakeTilePatchesForViewerLocked(viewer, ruleSet.PerceptionChunkRadius);
        }
        else if (wantFullTileStream)
        {
            var oldChunk = viewer.LastStaticGeometryChunk;
            // Global chunk walks: stream only newly visible chunks (~3 of 9) so opens stay thin.
            var useDelta = !forceStaticGeometry
                && !hardGeometryRefresh
                && !catchUpDue
                && !structuralGeometryDue
                && neighborhoodChanged
                && viewer.LastStaticGeometryZoneId is not null
                && oldChunk.X != int.MinValue;
            var allTiles = useDelta
                ? _worldMap.GetTilesInGlobalNeighborhoodDelta(
                    oldChunk, viewer.CurrentChunk, ruleSet.PerceptionChunkRadius)
                : _worldMap.GetTilesInGlobalNeighborhood(viewer.CurrentChunk, ruleSet.PerceptionChunkRadius);
            // Empty array (not null) means "clear overrides"; null on the wire means "unchanged".
            visibleTerrain = useDelta
                ? null
                : _worldMap.GetTerrainVerticesInGlobalNeighborhood(viewer.CurrentChunk, ruleSet.PerceptionChunkRadius);
            viewer.LastStaticGeometryZoneId = ch.ZoneId;
            viewer.LastStaticGeometryChunk = viewer.CurrentChunk;
            viewer.LastStaticGeometryVersion = _worldGeometryVersion;
            viewer.LastStaticGeometryTick = tick;
            viewer.LastTilePatchEpoch = _tilePatchEpoch;
            viewer.SoftSeamTransferPending = false;
            // Tick-driven opens are header-only; hub force keeps the first slice for immediacy.
            (visibleTiles, tileStream) = BeginTileStreamLocked(
                viewer,
                allTiles,
                viewer.NetQuality,
                attachFirstSlice: forceStaticGeometry,
                replace: !useDelta);
        }
        else
        {
            visibleTiles = TakeTilePatchesForViewerLocked(viewer, ruleSet.PerceptionChunkRadius);
        }

        List<DamageEventSnapshot>? visibleDamageEvents = null;
        foreach (var ev in _damageEvents)
        {
            if (string.Equals(ev.ZoneId, ch.ZoneId, StringComparison.Ordinal) &&
                ev.Chunk.IsWithinNeighborhood(viewer.CurrentChunk, ruleSet.PerceptionChunkRadius))
            {
                visibleDamageEvents ??= new List<DamageEventSnapshot>();
                visibleDamageEvents.Add(ev.ToSnapshot());
            }
        }

        var visibleWorldContainers = GetVisibleWorldContainersLocked(viewer, ruleSet.PerceptionChunkRadius);
        var visibleNpcs = GetVisibleNpcsLocked(viewer, ruleSet.PerceptionChunkRadius);
        var npcFingerprint = FingerprintNpcs(visibleNpcs);
        IReadOnlyList<WorldNpcSnapshot>? npcPayload = null;
        IReadOnlyList<WorldNpcMotionSnapshot>? npcMotions = null;
        var npcDelta = false;
        // Any stream header / in-flight neighborhood stream: keep NPCs off hot packets
        // (was ~5KB of the fat opens). Fingerprint stays stale until the next hot-only send.
        var deferNpcsForStream = tileStream is not null || viewer.PendingTileChunks.Count > 0;
        if (deferNpcsForStream && !forceStaticGeometry)
        {
            // omit — fingerprints unchanged so the first hot-only packet still ships a full catalog
        }
        else if (visibleNpcs.Count == 0)
        {
            // Empty array clears client NPC list; null means "unchanged".
            npcPayload = Array.Empty<WorldNpcSnapshot>();
            viewer.LastNpcFingerprint = npcFingerprint;
            viewer.LastNpcPresenceFingerprint = FingerprintNpcPresence(visibleNpcs);
            viewer.LastNpcItemFingerprints.Clear();
        }
        else if (!forceStaticGeometry
                 && viewer.LastNpcFingerprint == npcFingerprint
                 && viewer.LastNetSendTick > 0)
        {
            // omit — identical quantized pose/vitals set
        }
        else
        {
            var presenceFp = FingerprintNpcPresence(visibleNpcs);
            var needFullReplace = forceStaticGeometry
                                  || viewer.LastNetSendTick <= 0
                                  || viewer.LastNpcPresenceFingerprint != presenceFp
                                  || viewer.LastNpcItemFingerprints.Count == 0;

            if (needFullReplace)
            {
                npcPayload = visibleNpcs;
                viewer.LastNpcPresenceFingerprint = presenceFp;
                viewer.LastNpcFingerprint = npcFingerprint;
                viewer.LastNpcItemFingerprints.Clear();
                for (var i = 0; i < visibleNpcs.Count; i++)
                {
                    var n = visibleNpcs[i];
                    viewer.LastNpcItemFingerprints[n.NpcId] = FingerprintNpcItem(n);
                }
            }
            else
            {
                // Same neighborhood membership — ship only NPCs whose quantized pose/vitals changed.
                List<WorldNpcMotionSnapshot>? motions = null;
                for (var i = 0; i < visibleNpcs.Count; i++)
                {
                    var n = visibleNpcs[i];
                    var itemFp = FingerprintNpcItem(n);
                    if (viewer.LastNpcItemFingerprints.TryGetValue(n.NpcId, out var prev) && prev == itemFp)
                    {
                        continue;
                    }

                    motions ??= new List<WorldNpcMotionSnapshot>(4);
                    motions.Add(ToNpcMotion(n));
                    viewer.LastNpcItemFingerprints[n.NpcId] = itemFp;
                }

                viewer.LastNpcFingerprint = npcFingerprint;
                if (motions is { Count: > 0 })
                {
                    npcDelta = true;
                    npcMotions = motions;
                }
            }
        }

        var raw = new WorldStateSnapshot(
            ServerTick: tick,
            ZoneId: ch.ZoneId,
            SelfCharacterId: ch.Id,
            ChunkX: viewer.CurrentChunk.X,
            ChunkY: viewer.CurrentChunk.Y,
            Entities: entities,
            SelfCore: selfCorePayload,
            AuraCells: auraCells,
            ActiveEffects: visibleEffects,
            ForgedConstructs: visibleConstructs,
            RulerZones: visibleRulerZones,
            WorldFields: visibleWorldFields,
            WorldTiles: visibleTiles,
            TerrainVertices: visibleTerrain,
            DamageEvents: visibleDamageEvents,
            WorldContainers: visibleWorldContainers.Count > 0 ? visibleWorldContainers : null,
            Npcs: npcPayload,
            WorldTimeOfDayHours: MathF.Round(_worldTimeOfDayHours, 2),
            NetSendStride: Math.Max(1, netSendStride),
            TileStream: tileStream,
            NpcDelta: npcDelta,
            NpcMotions: npcMotions);

        return ruleSet.FilterSnapshot(raw);
    }

    /// <summary>Tile-only follow-up packet while draining a capped neighborhood stream.</summary>
    private WorldStateSnapshot BuildTileDripSnapshotLocked(SimulatedPlayer viewer, long tick)
    {
        var (tiles, stream) = DequeueTileChunkLocked(viewer);
        var ch = viewer.Character;
        return new WorldStateSnapshot(
            ServerTick: tick,
            ZoneId: ch.ZoneId,
            SelfCharacterId: ch.Id,
            ChunkX: viewer.CurrentChunk.X,
            ChunkY: viewer.CurrentChunk.Y,
            Entities: Array.Empty<WorldEntitySnapshot>(),
            SelfCore: null,
            WorldTiles: tiles,
            // Keep authentic TOD on drips so older clients (or any HUD path) cannot snap to default 0 (= night).
            WorldTimeOfDayHours: MathF.Round(_worldTimeOfDayHours, 2),
            NetSendStride: 1,
            TileStream: stream);
    }

    private readonly record struct TilePatchKey(string ZoneId, int TileX, int TileY, int ZMilli)
    {
        public static TilePatchKey From(string zoneId, int tileX, int tileY, float z) =>
            new(zoneId, tileX, tileY, (int)MathF.Round(z * 1000f));

        public static TilePatchKey From(WorldTile tile) =>
            From(tile.ZoneId, tile.TileX, tile.TileY, tile.Z);
    }

    private WorldTileSnapshot ToTileSnapshot(WorldTile tile)
    {
        var tileX = tile.TileX;
        var tileY = tile.TileY;
        if (_chunkWorld.TryGetPlacement(tile.ZoneId, out var placement))
        {
            tileX = placement.ToGlobalTileX(tile.TileX);
            tileY = placement.ToGlobalTileY(tile.TileY);
        }

        return new WorldTileSnapshot(
            tileX,
            tileY,
            tile.Z,
            tile.TileType,
            MathF.Round(tile.Health, 1),
            MathF.Round(tile.MaxHealth, 1));
    }

    private void QueueTileUpsertLocked(WorldTile tile)
    {
        _tilePatchEpoch++;
        var snap = ToTileSnapshot(tile);
        _tilePatches[TilePatchKey.From(tile.ZoneId, snap.TileX, snap.TileY, tile.Z)] =
            (_tilePatchEpoch, snap);
        PruneTilePatchesLocked();
    }

    private void QueueTileDeleteLocked(string zoneId, int tileX, int tileY, float z)
    {
        _tilePatchEpoch++;
        var gx = tileX;
        var gy = tileY;
        if (_chunkWorld.TryGetPlacement(zoneId, out var placement))
        {
            gx = placement.ToGlobalTileX(tileX);
            gy = placement.ToGlobalTileY(tileY);
        }

        _tilePatches[TilePatchKey.From(zoneId, gx, gy, z)] = (
            _tilePatchEpoch,
            new WorldTileSnapshot(gx, gy, z, WorldTileTypes.Empty, 0f, 0f));
        PruneTilePatchesLocked();
    }

    private void PruneTilePatchesLocked()
    {
        // Keep a bounded patch window so late joiners fall back to catch-up streams instead of megabytes.
        const int maxEntries = 512;
        if (_tilePatches.Count <= maxEntries)
        {
            return;
        }

        var minKeep = _tilePatchEpoch - maxEntries;
        var stale = _tilePatches.Where(p => p.Value.Version < minKeep).Select(p => p.Key).ToList();
        foreach (var key in stale)
        {
            _tilePatches.Remove(key);
        }
    }

    private List<WorldTileSnapshot>? TakeTilePatchesForViewerLocked(SimulatedPlayer viewer, int perceptionRadius)
    {
        if (viewer.LastTilePatchEpoch >= _tilePatchEpoch || _tilePatches.Count == 0)
        {
            return null;
        }

        List<WorldTileSnapshot>? list = null;
        long maxSeen = viewer.LastTilePatchEpoch;
        foreach (var (key, entry) in _tilePatches)
        {
            if (entry.Version <= viewer.LastTilePatchEpoch)
            {
                continue;
            }

            // key.TileX/Y are global (queued via placement).
            var chunk = ChunkCoord.FromPosition(key.TileX + 0.5f, key.TileY + 0.5f);
            if (!chunk.IsWithinNeighborhood(viewer.CurrentChunk, perceptionRadius))
            {
                continue;
            }

            list ??= new List<WorldTileSnapshot>();
            list.Add(entry.Snapshot);
            if (entry.Version > maxSeen)
            {
                maxSeen = entry.Version;
            }
        }

        viewer.LastTilePatchEpoch = maxSeen;
        return list;
    }

    // Soft-seam ghost prefetch removed — global neighborhood streaming replaces tip remaps.
    private IReadOnlyList<WorldTileSnapshot>? MergeSeamGhostTilesLocked_Deprecated(
        SimulatedPlayer viewer,
        IReadOnlyList<WorldTileSnapshot>? existingPatches)
    {
        if (viewer.CorridorHandoffCooldownRemaining > 0.05f)
        {
            return existingPatches;
        }

        var ch = viewer.Character;
        if (!SacredValleyPathNetworkCatalog.TryFindNearbySeamHandoff(ch.ZoneId, ch.X, ch.Y, out var handoff))
        {
            viewer.LastSeamHandoffKey = null;
            return existingPatches;
        }

        var seamKey = $"{handoff.FromZoneId}>{handoff.ToZoneId}@{handoff.TriggerX},{handoff.TriggerY}";
        // Stream once per approach; re-send only if the player left proximity and returned.
        if (string.Equals(viewer.LastSeamHandoffKey, seamKey, StringComparison.Ordinal))
        {
            return existingPatches;
        }

        var arriveChunk = ChunkCoord.FromPosition(handoff.ArriveX, handoff.ArriveY);
        // Mouth chunk only (radius 0) — Option 3 prefetch as a seam subroutine, not a second 3×3.
        var destTiles = _worldMap.GetTilesInNeighborhood(handoff.ToZoneId, arriveChunk, chunkRadius: 0);
        if (destTiles.Count == 0)
        {
            return existingPatches;
        }

        var budget = ClientNetQualityBudgets.MaxTilesPerMessage(viewer.NetQuality);
        var already = existingPatches?.Count ?? 0;
        var room = Math.Max(0, budget - already);
        if (room <= 0)
        {
            return existingPatches;
        }

        var ghosts = new List<WorldTileSnapshot>(Math.Min(room, destTiles.Count));
        foreach (var tile in destTiles)
        {
            if (ghosts.Count >= room)
            {
                break;
            }

            SacredValleyPathNetworkCatalog.RemapDestToFrom(
                handoff,
                tile.TileX + 0.5f,
                tile.TileY + 0.5f,
                out var fromX,
                out var fromY);
            var ghostX = (int)MathF.Floor(fromX);
            var ghostY = (int)MathF.Floor(fromY);
            // Keep ghosts in/near the outward strip past the tip so they don't stomp inland tiles.
            var outDx = ghostX - handoff.TriggerX;
            var outDy = ghostY - handoff.TriggerY;
            var along = handoff.OutwardX != 0
                ? outDx * handoff.OutwardX
                : outDy * handoff.OutwardY;
            if (along < -1f || along > ChunkCoord.ChunkSize + 2f)
            {
                continue;
            }

            ghosts.Add(tile with { TileX = ghostX, TileY = ghostY });
        }

        if (ghosts.Count == 0)
        {
            return existingPatches;
        }

        viewer.LastSeamHandoffKey = seamKey;
        if (existingPatches is null || existingPatches.Count == 0)
        {
            return ghosts;
        }

        var merged = new List<WorldTileSnapshot>(already + ghosts.Count);
        merged.AddRange(existingPatches);
        merged.AddRange(ghosts);
        return merged;
    }

    private static (IReadOnlyList<WorldTileSnapshot> Tiles, WorldTileStreamInfo Stream) BeginTileStreamLocked(
        SimulatedPlayer viewer,
        IReadOnlyList<WorldTileSnapshot> allTiles,
        ClientNetQuality quality,
        bool attachFirstSlice = true,
        bool replace = true)
    {
        viewer.PendingTileChunks.Clear();
        viewer.TileStreamGeneration++;
        viewer.TileStreamTotal = allTiles.Count;
        viewer.TileStreamOffset = 0;
        viewer.TileStreamReplace = replace;
        viewer.TileStreamHeaderSent = false;

        if (allTiles.Count == 0)
        {
            viewer.TileStreamHeaderSent = true;
            return (
                Array.Empty<WorldTileSnapshot>(),
                new WorldTileStreamInfo(viewer.TileStreamGeneration, 0, 0, Replace: replace));
        }

        var maxPerMessage = ClientNetQualityBudgets.MaxTilesPerMessage(quality);
        for (var i = 0; i < allTiles.Count; i += maxPerMessage)
        {
            var len = Math.Min(maxPerMessage, allTiles.Count - i);
            var slice = new WorldTileSnapshot[len];
            for (var j = 0; j < len; j++)
            {
                slice[j] = allTiles[i + j];
            }

            viewer.PendingTileChunks.Enqueue(slice);
        }

        if (!attachFirstSlice)
        {
            // Announce generation on the hot packet without packing tile bytes beside SelfCore/NPCs.
            viewer.TileStreamHeaderSent = true;
            return (
                Array.Empty<WorldTileSnapshot>(),
                new WorldTileStreamInfo(viewer.TileStreamGeneration, 0, viewer.TileStreamTotal, Replace: replace));
        }

        return DequeueTileChunkLocked(viewer);
    }

    private static (IReadOnlyList<WorldTileSnapshot> Tiles, WorldTileStreamInfo Stream) DequeueTileChunkLocked(
        SimulatedPlayer viewer)
    {
        if (viewer.PendingTileChunks.Count == 0)
        {
            return (
                Array.Empty<WorldTileSnapshot>(),
                new WorldTileStreamInfo(viewer.TileStreamGeneration, viewer.TileStreamOffset, viewer.TileStreamTotal, Replace: false));
        }

        var slice = viewer.PendingTileChunks.Dequeue();
        var offset = viewer.TileStreamOffset;
        viewer.TileStreamOffset += slice.Length;
        // Replace only once per generation — if Begin already announced the header, drips never replace.
        var replace = offset == 0 && !viewer.TileStreamHeaderSent && viewer.TileStreamReplace;
        viewer.TileStreamHeaderSent = true;
        return (
            slice,
            new WorldTileStreamInfo(
                Generation: viewer.TileStreamGeneration,
                Offset: offset,
                Total: viewer.TileStreamTotal,
                Replace: replace));
    }

    /// <summary>0.25-world-unit buckets — ignore AI micro-wobble so hot packets stay quiet.</summary>
    private static int QuantizeNpcCoord(float value) => (int)MathF.Round(value * 4f);

    private static int QuantizeNpcFacing(float value) => (int)MathF.Round(value * 5f);

    private static long FingerprintNpcItem(WorldNpcSnapshot n)
    {
        long hash = 17;
        hash = hash * 31 + n.NpcId.GetHashCode();
        hash = hash * 31 + QuantizeNpcCoord(n.X);
        hash = hash * 31 + QuantizeNpcCoord(n.Y);
        hash = hash * 31 + QuantizeNpcCoord(n.Z);
        hash = hash * 31 + QuantizeNpcFacing(n.FacingX);
        hash = hash * 31 + QuantizeNpcFacing(n.FacingY);
        hash = hash * 31 + (int)MathF.Round(n.Health);
        hash = hash * 31 + (n.CurrentDuty?.GetHashCode() ?? 0);
        hash = hash * 31 + (n.IsAlive ? 1 : 0);
        hash = hash * 31 + (n.IsHostile ? 1 : 0);
        hash = hash * 31 + (n.CanTalk ? 1 : 0);
        return hash;
    }

    private static long FingerprintNpcPresence(IReadOnlyList<WorldNpcSnapshot> npcs)
    {
        long hash = 17;
        // Order-independent: xor id hashes so list order never forces a full replace.
        for (var i = 0; i < npcs.Count; i++)
        {
            hash ^= npcs[i].NpcId.GetHashCode();
        }

        hash = hash * 31 + npcs.Count;
        return hash;
    }

    private static long FingerprintNpcs(IReadOnlyList<WorldNpcSnapshot> npcs)
    {
        long hash = 17;
        for (var i = 0; i < npcs.Count; i++)
        {
            hash = hash * 31 + FingerprintNpcItem(npcs[i]);
        }

        hash = hash * 31 + npcs.Count;
        return hash;
    }

    private static WorldNpcMotionSnapshot ToNpcMotion(WorldNpcSnapshot n) => new(
        NpcId: n.NpcId,
        X: n.X,
        Y: n.Y,
        Z: n.Z,
        FacingX: n.FacingX,
        FacingY: n.FacingY,
        ChunkX: n.ChunkX,
        ChunkY: n.ChunkY,
        Health: n.Health,
        CurrentDuty: n.CurrentDuty,
        IsHostile: n.IsHostile,
        CanTalk: n.CanTalk,
        IsAlive: n.IsAlive);

    /// <summary>
    /// Coarse SelfCore fingerprint — omit the fat HUD blob when madra/action/flags are unchanged.
    /// </summary>
    private static long FingerprintSelfCore(PlayerCoreSnapshot core)
    {
        long hash = 17;
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.MadraCurrent);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.MadraMax);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.CoreDensity);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.ChannelStrain);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.MadraRegenRate);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.Hunger);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.Thirst);
        hash = hash * 31 + (core.IsBurned ? 1 : 0);
        hash = hash * 31 + (core.CanFocus ? 1 : 0);
        hash = hash * 31 + (core.CanCastStriker ? 1 : 0);
        hash = hash * 31 + (core.CanBreakthrough ? 1 : 0);
        hash = hash * 31 + (core.ActiveAction?.GetHashCode() ?? 0);
        hash = hash * 31 + (core.ActiveCyclingTechnique?.GetHashCode() ?? 0);
        hash = hash * 31 + (core.ActiveCoreId.GetHashCode());
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.ItemActionCooldownRemaining);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.RepairCastRemaining);
        hash = hash * 31 + (core.Celebrations is { Count: > 0 } ? 1 : 0);
        hash = hash * 31 + (core.ActiveEnforcer?.Target?.GetHashCode() ?? 0);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.ActiveEnforcer?.RemainingSeconds ?? 0f);
        hash = hash * 31 + BitConverter.SingleToInt32Bits(core.CyclingFlow?.FlowQuality ?? 0f);
        hash = hash * 31 + (core.CyclingFlow?.IsManualActive == true ? 1 : 0);
        return hash;
    }

    private bool RemoveInternal(
        string connectionId,
        out ActiveSession? removedSession,
        out PlayerCharacter? latestCharacter)
    {
        if (!_players.Remove(connectionId, out var player))
        {
            removedSession = null;
            latestCharacter = null;
            return false;
        }

        _spatialGrid.Remove(player.CurrentChunk, connectionId);
        removedSession = player.Session;
        latestCharacter = player.Character.Clone();
        return true;
    }

    private sealed class SimulatedPlayer
    {
        public SimulatedPlayer(ActiveSession session, PlayerCharacter character, ChunkCoord initialChunk)
        {
            Session = session;
            Character = character;
            CurrentChunk = initialChunk;
            PathSignature = PersonalPathSignature.FromCharacter(character);
            Circulator = new CyclingCirculator(character.ResonanceSeed, character.EnsureActiveCore().ActiveCyclingTechnique);
            Weaver = new TechniqueWeaver(PathSignature);
        }

        public ActiveSession Session { get; set; }
        public PlayerCharacter Character { get; }
        /// <summary>Copied from <see cref="Account.IsAdmin"/> at EnterWorld — visibility-only for craft book, etc.</summary>
        public bool IsAdmin { get; set; }
        public PersonalPathSignature PathSignature { get; }
        public CyclingCirculator Circulator { get; }
        public TechniqueWeaver Weaver { get; }
        public ActiveEnforcerState? ActiveEnforcer { get; set; }
        public string? PendingCustomTechniqueName { get; set; }
        public ChunkCoord CurrentChunk { get; set; }
        public MovementInput Input { get; set; } = MovementInput.Zero;
        public CoreAction ActiveAction { get; set; } = CoreAction.None;
        public float BurnSecondsRemaining { get; set; }
        public float StrikerCooldownRemaining { get; set; }
        public float ItemActionCooldownRemaining { get; set; }
        public PendingWorldAction? PendingAction { get; set; }
        public List<CelebrationNotice> PendingCelebrations { get; } = new();
        public float CoreSwitchStressWindow { get; set; }
        public string AuraResonanceStatus { get; set; } = "Neutral";
        public string LastAmbientAspect { get; set; } = AuraAspects.Pure;
        public string? LastAmbientSecondaryAspect { get; set; }
        public float LastAmbientDensity { get; set; }
        public float LastAmbientAmount { get; set; }
        /// <summary>Temporary Life overheal pool — decays and amplifies incoming damage while present.</summary>
        public float VitalOverflow { get; set; }
        public float WitherRemainingSeconds { get; set; }
        public float WitherMovePenalty { get; set; }
        public float WitherDamageTakenAmp { get; set; }
        public float FacingX { get; set; }
        public float FacingY { get; set; } = 1f;
        public float SecondsSinceDamaged { get; set; } = 10f;
        public float RespawnSecondsRemaining { get; set; }
        /// <summary>Accumulates while cycling toward the next Madra Regen skill XP pulse (~2.5s).</summary>
        public float MadraRegenXpAccumulator { get; set; }
        /// <summary>Accumulates while recovering from elevated channel heat toward Channel Toughness XP.</summary>
        public float ChannelToughnessXpAccumulator { get; set; }
        public bool IsDirtyForPersistence { get; set; }
        /// <summary>Last zone that received a full WorldTiles/TerrainVertices payload.</summary>
        public string? LastStaticGeometryZoneId { get; set; }
        public ChunkCoord LastStaticGeometryChunk { get; set; } = new(int.MinValue, int.MinValue);
        public long LastStaticGeometryVersion { get; set; } = -1;
        public long LastStaticGeometryTick { get; set; } = -10_000;
        public long LastNetSendTick { get; set; }
        public long LastTileDripTick { get; set; }
        public long LastTilePatchEpoch { get; set; }
        public ClientNetQuality NetQuality { get; set; } = ClientNetQuality.Mid;
        public long LastNpcFingerprint { get; set; } = long.MinValue;
        public long LastNpcPresenceFingerprint { get; set; } = long.MinValue;
        public Dictionary<Guid, long> LastNpcItemFingerprints { get; } = new();
        public long LastSelfCoreFingerprint { get; set; } = long.MinValue;
        public Queue<WorldTileSnapshot[]> PendingTileChunks { get; } = new();
        public long TileStreamGeneration { get; set; }
        public int TileStreamTotal { get; set; }
        public int TileStreamOffset { get; set; }
        public bool TileStreamReplace { get; set; } = true;
        public bool TileStreamHeaderSent { get; set; }
        /// <summary>Deprecated tip handoff cooldown (silent membership uses ZoneMembershipCooldownRemaining).</summary>
        public float CorridorHandoffCooldownRemaining { get; set; }
        /// <summary>Short cooldown after silent edge membership flips to avoid oscillation.</summary>
        public float ZoneMembershipCooldownRemaining { get; set; }
        /// <summary>Deprecated soft-seam flag; kept cleared. Hub travel nulls LastStaticGeometryZoneId.</summary>
        public bool SoftSeamTransferPending { get; set; }
        /// <summary>Deprecated seam ghost key.</summary>
        public string? LastSeamHandoffKey { get; set; }
    }

    private sealed class ActiveStrikerEffect
    {
        public ActiveStrikerEffect(
            Guid EffectId,
            Guid OwnerCharacterId,
            string ZoneId,
            ChunkCoord Chunk,
            string Aspect,
            string Style,
            float OriginX,
            float OriginY,
            float OriginZ,
            float DirX,
            float DirY,
            float Range,
            float DurationSeconds)
        {
            this.EffectId = EffectId;
            this.OwnerCharacterId = OwnerCharacterId;
            this.ZoneId = ZoneId;
            this.Chunk = Chunk;
            this.Aspect = Aspect;
            this.Style = Style;
            this.OriginX = OriginX;
            this.OriginY = OriginY;
            this.OriginZ = OriginZ;
            this.DirX = DirX;
            this.DirY = DirY;
            this.Range = Range;
            this.DurationSeconds = DurationSeconds;
        }

        public Guid EffectId { get; }
        public Guid OwnerCharacterId { get; }
        public string ZoneId { get; }
        public ChunkCoord Chunk { get; }
        public string Aspect { get; }
        public string Style { get; }
        public float OriginX { get; }
        public float OriginY { get; }
        public float OriginZ { get; }
        public float DirX { get; }
        public float DirY { get; }
        public float Range { get; }
        public float DurationSeconds { get; }
        public float AgeSeconds { get; set; }

        public StrikerEffectSnapshot ToSnapshot() =>
            new(
                EffectId: EffectId,
                OwnerCharacterId: OwnerCharacterId,
                Aspect: Aspect,
                Style: Style,
                OriginX: OriginX,
                OriginY: OriginY,
                OriginZ: OriginZ,
                DirX: DirX,
                DirY: DirY,
                Range: Range,
                Progress: Math.Clamp(AgeSeconds / DurationSeconds, 0f, 1f));
    }

    private sealed class ActiveEnforcerState
    {
        public required string Name { get; init; }
        public required string Aspect { get; init; }
        public required string Target { get; init; }
        public float RemainingSeconds { get; set; }
        public float TotalSeconds { get; init; }
        public float MoveSpeedBonus { get; init; }
        public float StrikePowerBonus { get; init; }
        public float StrainReduction { get; init; }
        public float DamageMitigation { get; init; }
        public float CarryEncumbranceRelief { get; init; }
        public float HealPerSecond { get; init; }
        public float OverhealCapacity { get; init; }
    }

    private enum PendingActionKind
    {
        Repair,
        Dig,
        Raise,
        Flatten,
        Build,
        Craft,
        Plant,
        Till,
        Harvest,
        Butcher
    }

    private sealed class PendingWorldAction
    {
        public required PendingActionKind Kind { get; init; }
        public required string Label { get; init; }
        public required float TotalSeconds { get; init; }
        public float RemainingSeconds { get; set; }
        public required string ZoneId { get; init; }
        public required float AnchorX { get; init; }
        public required float AnchorY { get; init; }
        public required float AnchorZ { get; init; }
        public required float MaxReach { get; init; }
        public int TargetX { get; init; }
        public int TargetY { get; init; }
        public float TargetZ { get; init; }
        public string? MaterialId { get; init; }
        public Guid? PreferredContainerId { get; init; }
        public Guid? PreferredItemId { get; init; }
        public string? BuildTileType { get; init; }
        public int DirtNeeded { get; init; }
        public int BaseDirtGain { get; init; }
        public string? CraftRecipeId { get; init; }
        public bool CraftUsedStation { get; init; }
        public float CraftQualityBonus { get; init; }
        public string? PlantSeedItemId { get; init; }
        public string? PlantTileType { get; init; }
        public string? ToolItemDefinitionId { get; init; }
    }

    private sealed class ActiveForgedConstruct(
        Guid ConstructId,
        Guid OwnerCharacterId,
        string ZoneId,
        ChunkCoord Chunk,
        string Name,
        string Aspect,
        string Shape,
        float X,
        float Y,
        float Z,
        float DirX,
        float DirY,
        float Radius,
        float DurationSeconds,
        float CasterCoreDensity = 0f,
        float PowerMultiplier = 1f,
        float AspectPotency = 1f)
    {
        public Guid ConstructId { get; } = ConstructId;
        public Guid OwnerCharacterId { get; } = OwnerCharacterId;
        public string ZoneId { get; } = ZoneId;
        public ChunkCoord Chunk { get; } = Chunk;
        public string Name { get; } = Name;
        public string Aspect { get; } = Aspect;
        public string Shape { get; } = Shape;
        public float X { get; } = X;
        public float Y { get; } = Y;
        public float Z { get; } = Z;
        public float DirX { get; } = DirX;
        public float DirY { get; } = DirY;
        public float Radius { get; } = Radius;
        public float DurationSeconds { get; } = DurationSeconds;
        public float CasterCoreDensity { get; } = CasterCoreDensity;
        public float PowerMultiplier { get; } = PowerMultiplier;
        public float AspectPotency { get; } = AspectPotency;
        public float AgeSeconds { get; set; }
        public float PulseTimer { get; set; }

        public ForgedConstructSnapshot ToSnapshot() =>
            new(
                ConstructId: ConstructId,
                OwnerCharacterId: OwnerCharacterId,
                Name: Name,
                Aspect: Aspect,
                Shape: Shape,
                X: X,
                Y: Y,
                Z: Z,
                DirX: DirX,
                DirY: DirY,
                Radius: Radius,
                RemainingRatio: Math.Clamp(1f - AgeSeconds / DurationSeconds, 0f, 1f));
    }

    private sealed class ActiveWorldFieldEffect(
        Guid FieldId,
        Guid? OwnerCharacterId,
        string ZoneId,
        ChunkCoord Chunk,
        string Kind,
        string Source,
        string Aspect,
        float X,
        float Y,
        float Z,
        float Radius,
        float Intensity,
        float DurationSeconds,
        WorldFieldKindRules Rules)
    {
        public Guid FieldId { get; } = FieldId;
        public Guid? OwnerCharacterId { get; } = OwnerCharacterId;
        public string ZoneId { get; } = ZoneId;
        public ChunkCoord Chunk { get; } = Chunk;
        public string Kind { get; } = Kind;
        public string Source { get; } = Source;
        public string Aspect { get; } = Aspect;
        public float X { get; } = X;
        public float Y { get; } = Y;
        public float Z { get; } = Z;
        public float Radius { get; set; } = Radius;
        public float Intensity { get; set; } = Intensity;
        public float DurationSeconds { get; set; } = DurationSeconds;
        public WorldFieldKindRules Rules { get; } = Rules;
        public float AgeSeconds { get; set; }
        public float PulseTimer { get; set; }

        public WorldFieldEffectSnapshot ToSnapshot() =>
            new(
                FieldId: FieldId,
                OwnerCharacterId: OwnerCharacterId,
                Kind: Kind,
                Source: Source,
                Aspect: Aspect,
                X: X,
                Y: Y,
                Z: Z,
                Radius: Radius,
                Intensity: MathF.Round(Intensity, 2),
                RemainingRatio: Math.Clamp(1f - AgeSeconds / MathF.Max(0.01f, DurationSeconds), 0f, 1f),
                ColorHint: Rules.ColorHint,
                CanPromoteToPersistent: WorldFieldEffectCatalog.CanPromoteToPersistent(Kind));
    }

    private sealed class ActiveRulerZone(
        Guid ZoneEffectId,
        Guid OwnerCharacterId,
        string ZoneId,
        ChunkCoord Chunk,
        string Name,
        string Aspect,
        float CenterX,
        float CenterY,
        float CenterZ,
        float Radius,
        float DurationSeconds,
        float CasterCoreDensity = 0f,
        float PowerMultiplier = 1f,
        float AspectPotency = 1f,
        bool IsHealingDomain = false)
    {
        public Guid ZoneEffectId { get; } = ZoneEffectId;
        public Guid OwnerCharacterId { get; } = OwnerCharacterId;
        public string ZoneId { get; } = ZoneId;
        public ChunkCoord Chunk { get; } = Chunk;
        public string Name { get; } = Name;
        public string Aspect { get; } = Aspect;
        public float CenterX { get; } = CenterX;
        public float CenterY { get; } = CenterY;
        public float CenterZ { get; } = CenterZ;
        public float Radius { get; } = Radius;
        public float DurationSeconds { get; } = DurationSeconds;
        public float CasterCoreDensity { get; } = CasterCoreDensity;
        public float PowerMultiplier { get; } = PowerMultiplier;
        public float AspectPotency { get; } = AspectPotency;
        public bool IsHealingDomain { get; } = IsHealingDomain;
        public float AgeSeconds { get; set; }
        public float PulseTimer { get; set; }

        public RulerZoneSnapshot ToSnapshot() =>
            new(
                ZoneEffectId: ZoneEffectId,
                OwnerCharacterId: OwnerCharacterId,
                Name: Name,
                Aspect: Aspect,
                CenterX: CenterX,
                CenterY: CenterY,
                CenterZ: CenterZ,
                Radius: Radius,
                Progress: Math.Clamp(AgeSeconds / DurationSeconds, 0f, 1f));
    }

    private sealed class ActiveDamageEvent(
        Guid EventId,
        string ZoneId,
        ChunkCoord Chunk,
        float X,
        float Y,
        float Z,
        float Amount,
        string Aspect,
        string TargetKind,
        string Tag,
        float DurationSeconds)
    {
        public Guid EventId { get; } = EventId;
        public string ZoneId { get; } = ZoneId;
        public ChunkCoord Chunk { get; } = Chunk;
        public float X { get; } = X;
        public float Y { get; } = Y;
        public float Z { get; } = Z;
        public float Amount { get; } = Amount;
        public string Aspect { get; } = Aspect;
        public string TargetKind { get; } = TargetKind;
        public string Tag { get; } = Tag;
        public float DurationSeconds { get; } = DurationSeconds;
        public float AgeSeconds { get; set; }

        public DamageEventSnapshot ToSnapshot() =>
            new(
                EventId: EventId,
                X: X,
                Y: Y,
                Z: Z,
                Amount: Amount,
                Aspect: Aspect,
                TargetKind: TargetKind,
                Tag: Tag,
                Progress: Math.Clamp(AgeSeconds / DurationSeconds, 0f, 1f));
    }
}
