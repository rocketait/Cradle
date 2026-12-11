using Game.Core.Spatial;

namespace Game.Core.Models;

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
    float FacingX,
    float FacingY,
    int ChunkX,
    int ChunkY,
    string ActiveAction,
    bool IsBurned);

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
    float DirX,
    float DirY,
    float Range,
    float Progress);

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
    CyclingFlowSnapshot? CyclingFlow = null);

/// <summary>
/// Stage-filtered world snapshot scoped to a specific player's zone and spatial chunk neighborhood.
/// <see cref="AuraCells"/> is strictly null for Foundation clients (sensory gating) and populated for Copper+.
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
    IReadOnlyList<StrikerEffectSnapshot>? ActiveEffects = null);
