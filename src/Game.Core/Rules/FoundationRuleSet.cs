using Game.Core.Models;

namespace Game.Core.Rules;

/// <summary>
/// Default rule set for Foundation-stage characters: standard movement, 3x3 spatial chunk visibility,
/// and strict sensory gating (Vital Aura cells and ambient aspect labels are stripped from snapshots).
/// </summary>
public sealed class FoundationRuleSet : IStageRuleSet
{
    public string StageName => "Foundation";

    public float BaseMoveSpeed => 4.125f;

    public int PerceptionChunkRadius => 1;

    public bool CanPerceiveVitalAura => false;

    public WorldStateSnapshot FilterSnapshot(WorldStateSnapshot rawSnapshot)
    {
        var filteredCore = rawSnapshot.SelfCore is null
            ? null
            : rawSnapshot.SelfCore with
            {
                PerceivedAmbientAspect = null,
                PerceivedAmbientSecondaryAspect = null,
                PerceivedAmbientDensity = null,
                PerceivedAmbientAmount = null
            };

        return rawSnapshot with
        {
            SelfCore = filteredCore,
            AuraCells = null
        };
    }
}

/// <summary>
/// Rule set for Copper-stage characters: unlocks Copper Sight (receives 3x3 Vital Aura density cells
/// and exact ambient aspect readings) plus slightly faster movement speed.
/// </summary>
public sealed class CopperRuleSet : IStageRuleSet
{
    public string StageName => "Copper";

    public float BaseMoveSpeed => 4.6875f;

    public int PerceptionChunkRadius => 1;

    public bool CanPerceiveVitalAura => true;

    public WorldStateSnapshot FilterSnapshot(WorldStateSnapshot rawSnapshot) => rawSnapshot;
}

/// <summary>
/// Instance-scoped registry resolving a character's stage string to its <see cref="IStageRuleSet"/>.
/// </summary>
public sealed class StageRuleSetRegistry
{
    private readonly Dictionary<string, IStageRuleSet> _rules = new(StringComparer.OrdinalIgnoreCase);
    private readonly IStageRuleSet _fallback = new FoundationRuleSet();

    public StageRuleSetRegistry()
    {
        Register(_fallback);
        Register(new CopperRuleSet());
    }

    public void Register(IStageRuleSet ruleSet)
    {
        ArgumentNullException.ThrowIfNull(ruleSet);
        _rules[ruleSet.StageName] = ruleSet;
    }

    public IStageRuleSet Resolve(string? stage) =>
        !string.IsNullOrWhiteSpace(stage) && _rules.TryGetValue(stage, out var ruleSet)
            ? ruleSet
            : _fallback;
}
