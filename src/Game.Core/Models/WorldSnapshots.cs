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
/// Private internal Sacred Arts core telemetry sent only to the owning player.
/// </summary>
public sealed record PlayerCoreSnapshot(
    string CoreAspect,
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
    float ChannelStrain,
    bool IsBurned,
    bool CanFocus,
    bool CanBreakthrough,
    bool CanCastStriker,
    string StrikerLabel,
    string ActiveAction,
    string AuraResonanceStatus,
    string? PerceivedAmbientAspect,
    float? PerceivedAmbientDensity,
    float? PerceivedAmbientAmount);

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
