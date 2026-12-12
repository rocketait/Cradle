using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Server-authoritative technique weaving simulator for one player.
/// After a player draws a Madra path on the Paper Doll, they use the exact same cycling controls
/// (Pressure, Expand/Contract, Direction toggle, and Breath rhythm) to push Madra along their drawn
/// path from 0% to 100%, binding the completed technique into their spirit.
/// </summary>
public sealed class TechniqueWeaver
{
    private const float PressureRisePerSecond = 0.62f;
    private const float PressureDecayPerSecond = 0.34f;
    private const float BreathCooldownSeconds = 0.34f;

    private readonly PersonalPathSignature _signature;
    private List<PathPoint> _drawnPath = new();
    private TechniquePathAnalysis? _analysis;
    private CyclingControlInput _input;

    private bool _isTechniqueMode;
    private int _flowDirection = 1;
    private float _pressureLevel;
    private float _breathPhase;
    private float _breathSyncScore;
    private float _breathCooldown;
    private float _weaveProgress; // 0..1
    private float _weaveQualityAccum;
    private float _weaveSampleTime;
    private string _lastBreathRating = "Ready";
    private string _statusMessage = "Draw a path on the Paper Doll, then hold Pressure + Breath to weave.";
    private bool _blockedByAura;

    public TechniqueWeaver(PersonalPathSignature signature)
    {
        _signature = signature;
        _flowDirection = signature.PreferredFlowDirection;
    }

    public bool IsTechniqueMode => _isTechniqueMode;
    public bool HasValidPath => _analysis is { IsValid: true } && _drawnPath.Count >= TechniquePathAnalyzer.MinPoints;
    public TechniquePathAnalysis? CurrentAnalysis => _analysis;
    public IReadOnlyList<PathPoint> DrawnPath => _drawnPath;
    public float WeaveProgress => _weaveProgress;
    public float PressureLevel => _pressureLevel;
    public bool IsBlockedByAura => _blockedByAura;

    public void SetMode(bool techniqueMode)
    {
        _isTechniqueMode = techniqueMode;
        if (!techniqueMode)
        {
            ResetControls();
        }
    }

    public TechniquePathAnalysis SetDrawnPath(
        IReadOnlyList<PathPoint> points,
        string coreAspect,
        string? preferredName = null,
        IReadOnlyList<string>? ownedCoreAspects = null)
    {
        _drawnPath = PlayerTechnique.ResampleUniformByArcLength(points, PlayerTechnique.MaxSerializedPathPoints);
        _analysis = TechniquePathAnalyzer.Analyze(_drawnPath, coreAspect, _signature, preferredName, ownedCoreAspects);
        _weaveProgress = 0f;
        _weaveQualityAccum = 0f;
        _weaveSampleTime = 0f;
        _blockedByAura = false;

        if (_analysis.IsValid)
        {
            _flowDirection = _analysis.PreferredDirection;
            _statusMessage = _analysis.ValidationMessage
                ?? $"Path classified as {_analysis.ResolvedAspect} {_analysis.TechniqueType}! Hold Pressure & Breath on beat to weave.";
        }
        else
        {
            _statusMessage = _analysis.ValidationMessage ?? "Draw a longer path on the Paper Doll.";
        }

        return _analysis;
    }

    public void ClearPath()
    {
        _drawnPath.Clear();
        _analysis = null;
        _weaveProgress = 0f;
        _weaveQualityAccum = 0f;
        _weaveSampleTime = 0f;
        _blockedByAura = false;
        _statusMessage = "Path cleared. Draw a new Madra path on the Paper Doll.";
        ResetControls();
    }

    public void SetControl(CyclingControlInput input)
    {
        if (input.FlowDirection != 0)
        {
            _flowDirection = Math.Sign(input.FlowDirection);
        }

        _input = new CyclingControlInput(
            Pressure: input.Pressure,
            FlowDirection: _flowDirection,
            RadialDir: Math.Clamp(input.RadialDir, -1, 1));
    }

    public int ToggleFlowDirection()
    {
        _flowDirection = -_flowDirection;
        _input = _input with { FlowDirection = _flowDirection };
        return _flowDirection;
    }

    /// <summary>
    /// Flips which end of the drawn path is the weave start: first-made ↔ last-made.
    /// Madra then moves along the reversed record; mid-weave progress is mirrored so the orb stays put.
    /// </summary>
    public TechniquePathAnalysis FlipPathOrder(
        string coreAspect,
        string? preferredName = null,
        IReadOnlyList<string>? ownedCoreAspects = null)
    {
        if (_drawnPath.Count < 2)
        {
            ToggleFlowDirection();
            return _analysis ?? TechniquePathAnalyzer.Analyze(
                Array.Empty<PathPoint>(),
                coreAspect,
                _signature,
                preferredName,
                ownedCoreAspects);
        }

        var preservedProgress = Math.Clamp(1f - _weaveProgress, 0f, 1f);
        var preservedQuality = _weaveQualityAccum;
        var preservedSample = _weaveSampleTime;
        var preservedBreath = _breathPhase;
        var preservedSync = _breathSyncScore;
        var preservedPressure = _pressureLevel;

        _drawnPath.Reverse();
        var analysis = SetDrawnPath(_drawnPath, coreAspect, preferredName, ownedCoreAspects);

        _weaveProgress = preservedProgress;
        _weaveQualityAccum = preservedQuality;
        _weaveSampleTime = preservedSample;
        _breathPhase = preservedBreath;
        _breathSyncScore = preservedSync;
        _pressureLevel = preservedPressure;
        _statusMessage = analysis.IsValid
            ? $"Flipped — weaving {analysis.ResolvedAspect} {analysis.TechniqueType} from the other end."
            : analysis.ValidationMessage ?? "Path flipped.";

        return analysis;
    }

    public void ResetControls()
    {
        _input = new CyclingControlInput(false, _flowDirection, 0);
        _pressureLevel = 0f;
    }

    /// <summary>
    /// Evaluates a rhythmic Breath press during technique weaving.
    /// On-beat breaths surge Madra progress forward along the drawn path; Ruler techniques fail if no aura is present.
    /// </summary>
    public (float StrainPenalty, bool CompletedWeave) TriggerBreathPulse(bool compatibleAuraAvailable)
    {
        if (!HasValidPath || _analysis is null)
        {
            _statusMessage = "Draw a path on the Paper Doll first!";
            return (0f, false);
        }

        if (_analysis.RequiresAmbientAura && !compatibleAuraAvailable)
        {
            _blockedByAura = true;
            _lastBreathRating = "No Aura!";
            _statusMessage = $"Ruler weave failed: requires {_analysis.ResolvedAspect} Vital Aura in this area to command!";
            return (1.2f, false);
        }

        _blockedByAura = false;

        if (_breathCooldown > 0f)
        {
            _breathSyncScore = MathF.Max(0f, _breathSyncScore - 0.14f);
            _lastBreathRating = "Rushed";
            return (0.4f, false);
        }

        _breathCooldown = BreathCooldownSeconds;
        var beatErr = MathF.Min(_breathPhase, 1f - _breathPhase);

        if (beatErr <= 0.18f)
        {
            _breathSyncScore = MathF.Min(1f, _breathSyncScore + 0.55f);
            _lastBreathRating = "Perfect!";
            _weaveProgress = MathF.Min(1f, _weaveProgress + 0.14f);
            _weaveQualityAccum += 1.0f * 0.25f;
            _weaveSampleTime += 0.25f;
            return (0f, _weaveProgress >= 0.999f);
        }

        if (beatErr <= 0.30f)
        {
            _breathSyncScore = MathF.Min(1f, _breathSyncScore + 0.30f);
            _lastBreathRating = "Good";
            _weaveProgress = MathF.Min(1f, _weaveProgress + 0.08f);
            _weaveQualityAccum += 0.78f * 0.20f;
            _weaveSampleTime += 0.20f;
            return (0f, _weaveProgress >= 0.999f);
        }

        _breathSyncScore = MathF.Max(0f, _breathSyncScore - 0.16f);
        _lastBreathRating = "Off-Beat";
        return (0.5f, false);
    }

    /// <summary>
    /// Advances technique weaving by one simulation tick.
    /// Returns extra strain and whether the weave just reached 100% completion.
    /// </summary>
    public (float ExtraStrain, float MadraSpent, bool CompletedWeave) Step(
        float dt,
        bool compatibleAuraAvailable,
        float availableMadra)
    {
        if (!_isTechniqueMode || !HasValidPath || _analysis is null)
        {
            if (_pressureLevel > 0f)
            {
                _pressureLevel = MathF.Max(0f, _pressureLevel - PressureDecayPerSecond * dt);
            }
            return (0f, 0f, false);
        }

        // Advance breath metronome at the drawn technique's required tempo.
        var bpm = _analysis.RequiredBpm;
        _breathPhase = (_breathPhase + dt * (bpm / 60f)) % 1f;
        if (_breathCooldown > 0f)
        {
            _breathCooldown = MathF.Max(0f, _breathCooldown - dt);
        }

        var breathDecay = 0.11f * (bpm / 56f);
        _breathSyncScore = MathF.Max(0f, _breathSyncScore - breathDecay * dt);

        // Update continuous vertical Pressure gauge.
        if (_input.Pressure)
        {
            _pressureLevel = MathF.Min(1f, _pressureLevel + PressureRisePerSecond * dt);
        }
        else if (_pressureLevel > 0f)
        {
            _pressureLevel = MathF.Max(0f, _pressureLevel - PressureDecayPerSecond * dt);
        }

        // Ruler check: cannot weave a Ruler technique without matching ambient Vital Aura!
        if (_analysis.RequiresAmbientAura && !compatibleAuraAvailable)
        {
            _blockedByAura = true;
            if (_input.Pressure)
            {
                _statusMessage = $"Ruler weave blocked: move into {_analysis.ResolvedAspect} Vital Aura to command it!";
                return (1.2f * dt, 0f, false);
            }
            _statusMessage = $"Ruler technique requires {_analysis.ResolvedAspect} ambient Vital Aura in this area.";
            return (0f, 0f, false);
        }

        _blockedByAura = false;

        if (_pressureLevel <= 0.06f)
        {
            // Gently decay incomplete weave if player lets Pressure drop to zero.
            if (_weaveProgress > 0f && _weaveProgress < 1f)
            {
                _weaveProgress = MathF.Max(0f, _weaveProgress - 0.04f * dt);
            }
            return (0f, 0f, false);
        }

        if (availableMadra <= 0.25f)
        {
            _statusMessage = "Not enough Madra in active core to weave this technique.";
            return (0f, 0f, false);
        }

        // Evaluate Pressure relative to this technique's sweet-spot band.
        float pressureScore;
        float extraStrain = 0.6f * dt;

        if (_pressureLevel >= _analysis.TargetPressureMin && _pressureLevel <= _analysis.TargetPressureMax)
        {
            pressureScore = 1.0f;
        }
        else if (_pressureLevel < _analysis.TargetPressureMin)
        {
            pressureScore = Math.Clamp(_pressureLevel / MathF.Max(0.05f, _analysis.TargetPressureMin), 0.1f, 1f);
        }
        else
        {
            var excess = _pressureLevel - _analysis.TargetPressureMax;
            pressureScore = Math.Clamp(1f - excess * 1.1f, 0.50f, 0.95f);
            extraStrain += (excess / 0.25f) * 2.2f * dt;
        }

        // Matching the path's natural flow direction & Radial focus (Contract for Striker/Enforcer, Expand for Forger/Ruler) gives bonus weave speed!
        float dirBonus = _flowDirection == _analysis.PreferredDirection ? 1.12f : 0.85f;
        float radialBonus = 1.0f;
        if (_input.RadialDir != 0)
        {
            var wantsExpand = _analysis.TechniqueType is TechniqueTypes.Forger or TechniqueTypes.Ruler;
            radialBonus = (wantsExpand && _input.RadialDir > 0) || (!wantsExpand && _input.RadialDir < 0) ? 1.15f : 0.90f;
        }

        // Base weave takes ~4.5–7 seconds of steady feathered Pressure + 2–4 on-beat Breaths.
        var weaveSpeed = 0.145f * pressureScore * dirBonus * radialBonus * (0.72f + 0.55f * _breathSyncScore);
        _weaveProgress = MathF.Min(1f, _weaveProgress + weaveSpeed * dt);
        _weaveQualityAccum += pressureScore * (0.65f + 0.35f * _breathSyncScore) * dt;
        _weaveSampleTime += dt;

        var madraSpent = MathF.Min(availableMadra, 1.4f * dt);
        _statusMessage = _weaveProgress >= 0.999f
            ? $"Weave complete! {_analysis.SuggestedName} bound to your spirit!"
            : $"Weaving {_analysis.TechniqueType}... {MathF.Round(_weaveProgress * 100f):F0}%";

        return (extraStrain, madraSpent, _weaveProgress >= 0.999f);
    }

    public float ConsumeCompletedWeaveQuality()
    {
        var quality = _weaveSampleTime > 0.05f
            ? Math.Clamp(_weaveQualityAccum / _weaveSampleTime, 0.5f, 1.0f)
            : 0.75f;
        _weaveProgress = 0f;
        _weaveQualityAccum = 0f;
        _weaveSampleTime = 0f;
        ResetControls();
        return quality;
    }

    public TechniqueWeaveSnapshot ToSnapshot(bool compatibleAuraAvailable)
    {
        var a = _analysis;
        var pMin = a?.TargetPressureMin ?? 0.45f;
        var pMax = a?.TargetPressureMax ?? 0.75f;
        var inZone = _pressureLevel >= pMin && _pressureLevel <= pMax;

        return new TechniqueWeaveSnapshot(
            IsTechniqueMode: _isTechniqueMode,
            HasValidPath: HasValidPath,
            ClassifiedType: a?.TechniqueType ?? TechniqueTypes.Striker,
            ResolvedAspect: a?.ResolvedAspect ?? AuraAspects.Pure,
            EnforcerTarget: a?.EnforcerTarget ?? EnforcerTargets.None,
            ForgerShape: a?.ForgerShape ?? ForgerShapes.None,
            SuggestedName: a?.SuggestedName ?? "Draw a Path",
            EffectSummary: a?.EffectSummary ?? _statusMessage,
            ResonanceFit: a?.ResonanceFit ?? 0f,
            WeaveProgress: MathF.Round(_weaveProgress, 3),
            PressureLevel: MathF.Round(_pressureLevel, 3),
            TargetPressureMin: pMin,
            TargetPressureMax: pMax,
            IsPressureInZone: inZone,
            BreathPhase: MathF.Round(_breathPhase, 3),
            BreathBpm: a?.RequiredBpm ?? 50f,
            BreathSyncScore: MathF.Round(_breathSyncScore, 2),
            LastBreathRating: _lastBreathRating,
            FlowDirection: _flowDirection,
            RequiresAmbientAura: a?.RequiresAmbientAura ?? false,
            CompatibleAuraAvailable: compatibleAuraAvailable,
            IsBlockedByAura: _blockedByAura,
            EstimatedMadraCost: a?.EstimatedMadraCost ?? 0f,
            EstimatedStrainCost: a?.EstimatedStrainCost ?? 0f,
            StatusMessage: _statusMessage);
    }
}
