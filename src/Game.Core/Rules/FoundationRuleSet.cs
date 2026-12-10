using Game.Core.Models;

namespace Game.Core.Rules;

/// <summary>
/// Default rule set for Foundation-stage characters: standard movement, 3x3 spatial chunk visibility,
/// and no Vital Aura perception (aura telemetry stays stripped until Copper Sight).
/// </summary>
public sealed class FoundationRuleSet : IStageRuleSet
{
    public string StageName => "Foundation";

    public float BaseMoveSpeed => 5.5f;

    public int PerceptionChunkRadius => 1;

    public bool CanPerceiveVitalAura => false;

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
