using Game.Core.Models;

namespace Game.Persistence.WriteBehind;

/// <summary>
/// Immutable snapshot of mutable character and core fields captured at the <see cref="System.Threading.Channels.Channel{T}"/>
/// boundary so the background flush worker never reads live mutable simulation state.
/// </summary>
public sealed record CharacterStateSnapshot(
    Guid CharacterId,
    string Stage,
    string ZoneId,
    float X,
    float Y,
    float Z,
    float Health,
    float MaxHealth,
    float Hunger,
    float MaxHunger,
    float Thirst,
    float MaxThirst,
    string CoreAspect,
    string? AttunementAspect,
    float AttunementProgress,
    float MadraCurrent,
    float MadraMax,
    float CoreDensity,
    float ChannelHeat,
    float CoreSwingThreshold,
    float OverchargeLimitRatio,
    float UnderchargeLimitRatio,
    float MadraRegenRate,
    float CycleEfficiencyMultiplier,
    float FocusEfficiencyMultiplier,
    float ChannelStrainMultiplier,
    float ChannelRecoveryRate,
    float CoreGrowthMultiplier,
    float OverchargeFatigue,
    float UnderchargeFatigue,
    Guid? ActiveCoreId,
    float CoreSplitRetentionRatio,
    float CoreSwitchStrainCost,
    IReadOnlyList<PlayerCore> Cores,
    IReadOnlyList<PlayerTechnique> Techniques,
    IReadOnlyList<PlayerSkill> Skills,
    string DiscoveredRecipesJson,
    string DiscoveredTechniqueIdsJson,
    string DiscoveredCyclingIdsJson,
    string QuestProgressJson,
    string FactionReputationJson,
    string UnlockedTeachIdsJson,
    DateTime LastSeenAt,
    int NextVersion);
