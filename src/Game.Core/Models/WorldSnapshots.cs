using Game.Core.Spatial;

namespace Game.Core.Models;

/// <summary>
/// Compact 3D world tile/structure entry included in <see cref="WorldStateSnapshot"/> for the player's chunk neighborhood.
/// </summary>
public sealed record WorldTileSnapshot(
    int TileX,
    int TileY,
    float Z,
    string TileType,
    float Health = 100f,
    float MaxHealth = 100f);

/// <summary>
/// Ephemeral floating combat/destruction damage event broadcast to nearby players for crisp visual feedback.
/// </summary>
public sealed record DamageEventSnapshot(
    Guid EventId,
    float X,
    float Y,
    float Z,
    float Amount,
    string Aspect,
    string TargetKind,
    string Tag,
    float Progress);

/// <summary>
/// Admin-sculpted ground elevation override at integer terrain vertex (VertexX, VertexY)
/// included in <see cref="WorldStateSnapshot"/> for the player's chunk neighborhood.
/// </summary>
public sealed record TerrainVertexSnapshot(
    int VertexX,
    int VertexY,
    float Z);

/// <summary>
/// Authoritative state of a single visible player entity sent to clients on world ticks.
/// </summary>
public sealed record WorldEntitySnapshot(
    Guid CharacterId,
    string Name,
    string Stage,
    string ZoneId,
    float X,
    float Y,
    float Z,
    float FacingX,
    float FacingY,
    int ChunkX,
    int ChunkY,
    string ActiveAction,
    bool IsBurned,
    string? ActiveEnforcerTarget = null,
    string? ActiveEnforcerAspect = null,
    float Health = 100f,
    float MaxHealth = 100f);

/// <summary>
/// Ephemeral authoritative Striker technique visual effect broadcast to nearby players in the 3x3 chunk neighborhood.
/// </summary>
public sealed record StrikerEffectSnapshot(
    Guid EffectId,
    Guid OwnerCharacterId,
    string Aspect,
    string Style,
    float OriginX,
    float OriginY,
    float OriginZ,
    float DirX,
    float DirY,
    float Range,
    float Progress);

/// <summary>
/// Persistent Forged Madra construct (Blade, Shield, or Orb) sculpted in the world by a Forger technique.
/// </summary>
public sealed record ForgedConstructSnapshot(
    Guid ConstructId,
    Guid OwnerCharacterId,
    string Name,
    string Aspect,
    string Shape,
    float X,
    float Y,
    float Z,
    float DirX,
    float DirY,
    float Radius,
    float RemainingRatio);

/// <summary>
/// Expanding Ruler technique domain commanding ambient Vital Aura across an area.
/// </summary>
public sealed record RulerZoneSnapshot(
    Guid ZoneEffectId,
    Guid OwnerCharacterId,
    string Name,
    string Aspect,
    float CenterX,
    float CenterY,
    float CenterZ,
    float Radius,
    float Progress);

/// <summary>
/// Ephemeral (or later SQL-promoted) world field: Burn, Puddle, Storm, Portal, etc.
/// </summary>
public sealed record WorldFieldEffectSnapshot(
    Guid FieldId,
    Guid? OwnerCharacterId,
    string Kind,
    string Source,
    string Aspect,
    float X,
    float Y,
    float Z,
    float Radius,
    float Intensity,
    float RemainingRatio,
    string ColorHint,
    bool CanPromoteToPersistent);

/// <summary>
/// Live server-authoritative state of the Paper Doll technique drawing &amp; weaving system.
/// </summary>
public sealed record TechniqueWeaveSnapshot(
    bool IsTechniqueMode,
    bool HasValidPath,
    string ClassifiedType,
    string ResolvedAspect,
    string EnforcerTarget,
    string ForgerShape,
    string SuggestedName,
    string EffectSummary,
    float ResonanceFit,
    float WeaveProgress,
    float PressureLevel,
    float TargetPressureMin,
    float TargetPressureMax,
    bool IsPressureInZone,
    float BreathPhase,
    float BreathBpm,
    float BreathSyncScore,
    string LastBreathRating,
    int FlowDirection,
    bool RequiresAmbientAura,
    bool CompatibleAuraAvailable,
    bool IsBlockedByAura,
    float EstimatedMadraCost,
    float EstimatedStrainCost,
    string StatusMessage);

/// <summary>
/// Summary of a bound Sacred Arts technique saved on the character (for Character Window &amp; quick-cast hotbar).
/// </summary>
public sealed record PlayerTechniqueSummarySnapshot(
    Guid Id,
    Guid CoreId,
    int SlotIndex,
    string Name,
    string TechniqueType,
    string Aspect,
    string EnforcerTarget,
    string ForgerShape,
    string PathPointsJson,
    float ResonanceScore,
    float BindingMastery,
    float MadraCost,
    float StrainCost,
    float PowerMultiplier);

/// <summary>
/// Short-lived celebratory HUD toast (skill level-up, technique mastery, breakthrough).
/// </summary>
public sealed record CelebrationNotice(
    string Kind,
    string Title,
    string Message);

/// <summary>
/// One node in the player's trade-skill tree (hidden hard-gated skills are omitted).
/// </summary>
public sealed record SkillNodeSnapshot(
    string SkillId,
    string Name,
    string? ParentId,
    string Description,
    float Level,
    float Progress01,
    float SpeedMult,
    float YieldMult,
    float QualityMult,
    bool IsSacredArtsMirror,
    int EffectsMask,
    int SortOrder,
    int Depth);

/// <summary>
/// Full visible skill tree for the Skills page.
/// </summary>
public sealed record SkillTreeSnapshot(
    IReadOnlyList<SkillNodeSnapshot> Skills,
    float MaxLevel);

/// <summary>
/// One ingredient line on a craft recipe card.
/// </summary>
public sealed record CraftIngredientSnapshot(
    string ItemDefinitionId,
    string DisplayName,
    int Quantity);

/// <summary>
/// One visible mundane craft recipe for the Craft book UI.
/// </summary>
public sealed record CraftRecipeSnapshot(
    string RecipeId,
    string Name,
    string Description,
    string Kind,
    string SkillActionKind,
    string? PrimarySkillId,
    string RequiredStationKind,
    bool AllowsHandCraft,
    bool StationInReach,
    float SoftGateSkillLevel,
    float DefaultCastSeconds,
    bool CanAttempt,
    string? BlockedReason,
    IReadOnlyList<CraftIngredientSnapshot> Inputs,
    IReadOnlyList<CraftIngredientSnapshot> Outputs,
    int SortOrder,
    bool RequiresDiscovery = false,
    bool IsDiscovered = true,
    bool MeetsSkillGate = true,
    bool HasMaterials = true);

/// <summary>
/// Filtered craft book for the logged-in character (soft gates + discovery).
/// Admins receive the full catalog with locked/missing-resource cards still marked uncraftable.
/// </summary>
public sealed record CraftBookSnapshot(
    IReadOnlyList<CraftRecipeSnapshot> Recipes,
    bool CraftExecutionEnabled,
    bool IsAdminView = false);

/// <summary>One known rune for the flat Runes page (no paper doll).</summary>
public sealed record RuneCardSnapshot(
    string Id,
    string Name,
    string Role,
    string Description,
    string InscribedItemId,
    string CanonicalPointsJson,
    float SoftGateSkillLevel,
    bool IsKnown);

/// <summary>Climb-first rune book for the flat draw UI.</summary>
public sealed record RuneBookSnapshot(
    IReadOnlyList<RuneCardSnapshot> Runes,
    bool IsAdminView = false);

/// <summary>
/// One action from an equipped weapon/tool, surfaced on the 1–8 ability hotbar after bound techniques.
/// </summary>
public sealed record EquippedItemActionSnapshot(
    Guid ContainerId,
    Guid ItemId,
    string ItemName,
    string IconGlyph,
    string EquipSlot,
    string ActionId,
    string Label,
    string Kind,
    string? Aspect,
    float Range,
    float CooldownSeconds);

/// <summary>
/// Active Enforcer technique buff currently reinforcing the player's Legs, Arms, or Full Body.
/// </summary>
public sealed record ActiveEnforcerBuffSnapshot(
    string Name,
    string Aspect,
    string Target,
    float RemainingSeconds,
    float TotalSeconds,
    float MoveSpeedBonus,
    float StrikePowerBonus,
    float StrainReduction,
    float DamageMitigation = 0f,
    float CarryEncumbranceRelief = 0f,
    float HealPerSecond = 0f,
    float VitalOverflow = 0f);

/// <summary>
/// Player's live manual cycling controls from the Character Paper Doll circulatory system.
/// </summary>
public readonly record struct CyclingControlInput(
    bool Pressure,
    int FlowDirection, // -1 = CCW, +1 = CW (0 = keep current persistent direction)
    int RadialDir);    // -1 = Contract inward, 0 = Hold, +1 = Expand outward

/// <summary>
/// Live server-authoritative snapshot of the player's Madra circulating through their body channels.
/// </summary>
public sealed record CyclingFlowSnapshot(
    bool IsManualActive,
    float StreamAngle,
    float AngularVelocity,
    float StreamRadius,
    float PressureLevel,
    float TargetPressureMin,
    float TargetPressureMax,
    bool IsPressureInZone,
    float BreathPhase,
    float BreathBpm,
    float BreathSyncScore,
    string LastBreathRating,
    float FlowQuality,
    string DetectedPattern,
    int CompletedLoops,
    bool PressureActive,
    int FlowDirection,
    int RadialDir);

/// <summary>
/// Compact per-core summary included in <see cref="PlayerCoreSnapshot"/> so players can view and switch split cores.
/// </summary>
public sealed record PlayerCoreSummarySnapshot(
    Guid CoreId,
    int CoreIndex,
    string Name,
    string DominantAspect,
    string AspectSummary,
    float MadraCurrent,
    float MadraMax,
    float CoreDensity,
    float CoreDensityStagePercent,
    float MadraRegenRate,
    string ActiveCyclingTechnique,
    bool IsActive);

/// <summary>
/// Private internal Sacred Arts core telemetry sent only to the owning player.
/// </summary>
public sealed record PlayerCoreSnapshot(
    string CoreAspect,
    string AspectSummary,
    float AspectPotency,
    string? AttunementAspect,
    float AttunementProgress,
    float MadraCurrent,
    float MadraMax,
    float OverfillMax,
    float NegativeMadraFloor,
    float CoreSwingThreshold,
    float OverchargeGrowthEfficiency,
    float UnderchargeGrowthEfficiency,
    float CoreDensity,
    float CoreDensityStagePercent,
    float CoreDensityTier,
    float MadraRegenRate,
    float ChannelStrain,
    bool IsBurned,
    bool CanFocus,
    bool CanBreakthrough,
    bool CanCastStriker,
    bool CanSplitCore,
    float CoreSplitRetentionRatio,
    float CoreSwitchStrainCost,
    string StrikerLabel,
    string ActiveAction,
    string ActiveCyclingTechnique,
    string? TargetPurifyAspect,
    string? TargetAspectRatioJson,
    string? TargetAspectRatioSummary,
    string AuraResonanceStatus,
    string? PerceivedAmbientAspect,
    string? PerceivedAmbientSecondaryAspect,
    float? PerceivedAmbientDensity,
    float? PerceivedAmbientAmount,
    Guid ActiveCoreId,
    string ActiveCoreName,
    IReadOnlyList<PlayerCoreSummarySnapshot> Cores,
    CyclingFlowSnapshot? CyclingFlow = null,
    TechniqueWeaveSnapshot? TechniqueWeave = null,
    IReadOnlyList<PlayerTechniqueSummarySnapshot>? Techniques = null,
    ActiveEnforcerBuffSnapshot? ActiveEnforcer = null,
    IReadOnlyList<EquippedItemActionSnapshot>? EquippedActions = null,
    float ItemActionCooldownRemaining = 0f,
    /// <summary>Seconds left on an in-progress labor cast (repair/dig/flatten/build).</summary>
    float RepairCastRemaining = 0f,
    /// <summary>Total cast length for the active labor action (for progress bars).</summary>
    float RepairCastTotal = 0f,
    /// <summary>Short label of the active labor action, if any.</summary>
    string? RepairCastLabel = null,
    /// <summary>Celebratory notices to show once (drained each snapshot).</summary>
    IReadOnlyList<CelebrationNotice>? Celebrations = null,
    float Hunger = 100f,
    float MaxHunger = 100f,
    float Thirst = 100f,
    float MaxThirst = 100f);

/// <summary>
/// Stage-filtered world snapshot scoped to a specific player's zone and spatial chunk neighborhood.
/// <see cref="AuraCells"/> is strictly null for Foundation clients (sensory gating) and populated for Copper+.
/// Large <see cref="WorldTiles"/> sets are streamed via <see cref="TileStream"/> in capped slices.
/// </summary>
public sealed record WorldStateSnapshot(
    long ServerTick,
    string ZoneId,
    Guid SelfCharacterId,
    int ChunkX,
    int ChunkY,
    IReadOnlyList<WorldEntitySnapshot> Entities,
    PlayerCoreSnapshot? SelfCore = null,
    IReadOnlyList<VitalAuraCell>? AuraCells = null,
    IReadOnlyList<StrikerEffectSnapshot>? ActiveEffects = null,
    IReadOnlyList<ForgedConstructSnapshot>? ForgedConstructs = null,
    IReadOnlyList<RulerZoneSnapshot>? RulerZones = null,
    IReadOnlyList<WorldFieldEffectSnapshot>? WorldFields = null,
    IReadOnlyList<WorldTileSnapshot>? WorldTiles = null,
    IReadOnlyList<TerrainVertexSnapshot>? TerrainVertices = null,
    IReadOnlyList<DamageEventSnapshot>? DamageEvents = null,
    IReadOnlyList<WorldContainerSnapshot>? WorldContainers = null,
    IReadOnlyList<WorldNpcSnapshot>? Npcs = null,
    /// <summary>In-game hour of day 0–24 (20 real minutes ≈ 1 day).</summary>
    float WorldTimeOfDayHours = 0f,
    /// <summary>
    /// Sim ticks between this broadcast and the previous one for this client (1 = every tick).
    /// Client packet-loss math must use this so intentional 10 Hz / idle 5 Hz sends are not counted as drops.
    /// </summary>
    int NetSendStride = 1,
    /// <summary>
    /// When set, <see cref="WorldTiles"/> is one slice of a streamed neighborhood refresh.
    /// Offset 0 + Replace marks a full-neighborhood generation; clients must keep prior tiles until
    /// the generation is complete, then prune — never clear-before-apply mid-stream.
    /// </summary>
    WorldTileStreamInfo? TileStream = null,
    /// <summary>
    /// When true, apply <see cref="NpcMotions"/> onto the client's existing NPC list by id.
    /// Full catalog replaces still use <see cref="Npcs"/> with <c>NpcDelta == false</c>
    /// (presence change, first hot after stream, forced geometry).
    /// </summary>
    bool NpcDelta = false,
    /// <summary>Changed NPC pose/vitals only — paired with <see cref="NpcDelta"/>.</summary>
    IReadOnlyList<WorldNpcMotionSnapshot>? NpcMotions = null);

/// <summary>
/// Metadata for a capped world-tile slice so Wei-sized neighborhoods never arrive as one giant WS frame.
/// <see cref="Replace"/> means "this generation is authoritative when complete", not "wipe now".
/// </summary>
public sealed record WorldTileStreamInfo(
    long Generation,
    int Offset,
    int Total,
    bool Replace);
