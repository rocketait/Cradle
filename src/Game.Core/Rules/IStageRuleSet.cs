using Game.Core.Models;

namespace Game.Core.Rules;

/// <summary>
/// Stage-specific simulation and sensory-gating strategy (Foundation, Copper, Iron, Jade, etc.).
/// Keeps progression mechanics and perception filtering cleanly decoupled from networking and rendering.
/// </summary>
public interface IStageRuleSet
{
    string StageName { get; }

    float BaseMoveSpeed { get; }

    /// <summary>
    /// Spatial chunk radius visible to players at this stage (1 = 3x3 chunk neighborhood).
    /// </summary>
    int PerceptionChunkRadius { get; }

    /// <summary>
    /// Controls whether Vital Aura packets are included in snapshots (false for Foundation, true for Copper+).
    /// </summary>
    bool CanPerceiveVitalAura { get; }

    WorldStateSnapshot FilterSnapshot(WorldStateSnapshot rawSnapshot);
}
