using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Server-authoritative circulatory system simulator for one player.
/// Models Madra pushed from the core around concentric body channels using a continuous Pressure
/// intensity gauge (feathering inside each pattern's target sweet spot), pattern-specific Breath
/// tempos (from 26 BPM slow grinding breaths up to 72 BPM rapid pulls), a single persistent
/// rotation direction toggle (CW / CCW), and Expand/Contract radial depth.
/// </summary>
public sealed class CyclingCirculator
{
    public const float MinRadius = 0.20f;
    public const float MaxRadius = 1.00f;

    private const float RadialSpeedPerSecond = 0.58f;
    private const float PressureRisePerSecond = 0.62f;
    private const float PressureDecayPerSecond = 0.34f;
    private const float ActiveInactivityTimeoutSeconds = 3.0f;
    private const float BreathCooldownSeconds = 0.34f;

    private readonly record struct PatternProfile(
        float BaseBpm,
        float TargetPressureMin,
        float TargetPressureMax,
        int PreferredFlowDirection = 1);

    private static readonly Dictionary<string, PatternProfile> Profiles =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [CyclingTechniques.PurificationWheel] = new(BaseBpm: 18f, TargetPressureMin: 0.72f, TargetPressureMax: 0.94f, PreferredFlowDirection: -1),
            [CyclingTechniques.StillWater] = new(BaseBpm: 24f, TargetPressureMin: 0.14f, TargetPressureMax: 0.36f),
            [CyclingTechniques.RefiningFilter] = new(BaseBpm: 32f, TargetPressureMin: 0.42f, TargetPressureMax: 0.66f, PreferredFlowDirection: -1),
            [CyclingTechniques.Wellspring] = new(BaseBpm: 38f, TargetPressureMin: 0.34f, TargetPressureMax: 0.58f),
            ["Focus"] = new(BaseBpm: 44f, TargetPressureMin: 0.65f, TargetPressureMax: 0.90f),
            // Aspect Imprint: slow soak — wide outer orbit, moderate pressure, measured breaths.
            [CyclingTechniques.AspectImprint] = new(BaseBpm: 28f, TargetPressureMin: 0.30f, TargetPressureMax: 0.52f),
            [CyclingTechniques.Balanced] = new(BaseBpm: 56f, TargetPressureMin: 0.40f, TargetPressureMax: 0.66f),
            // Ravenous Draw: frantic CCW straw gulp — rapid breaths, high pressure, Expand↔Contract pumping.
            [CyclingTechniques.RavenousDraw] = new(BaseBpm: 84f, TargetPressureMin: 0.72f, TargetPressureMax: 0.96f, PreferredFlowDirection: -1)
        };

    private readonly float _personalBpmOffset;
    private CyclingControlInput _input;

    private int _flowDirection = 1; // Persistent direction: +1 = Clockwise (CW), -1 = Counter-Clockwise (CCW)
    private float _streamAngle;
    private float _angularVelocity;
    private float _streamRadius = 0.52f;
    private float _pressureLevel;
    private float _currentBreathBpm;
    private float _breathPhase;
    private float _breathSyncScore;
    private float _breathCooldown;
    private float _inactivityTimer;
    private float _accumulatedAngle;
    private float _recentMinRadius = 0.52f;
    private float _recentMaxRadius = 0.52f;
    private string _lastBreathRating = "Ready";
    private string _preferredPattern = CyclingTechniques.Balanced;
    private string _detectedPattern = CyclingTechniques.Balanced;
    private bool _selectionOverrideActive = true;
    private int _completedLoops;
    private float _flowQuality;

    public CyclingCirculator(int resonanceSeed, string initialPattern = CyclingTechniques.Balanced)
    {
        // Subtle per-character harmonic offset (-2..+2 BPM) applied atop each pattern's base tempo.
        _personalBpmOffset = (Math.Abs(resonanceSeed) % 5) - 2f;
        SelectPreferredPattern(initialPattern);
    }

    public bool IsManualActive =>
        _inactivityTimer > 0f || _input.Pressure || _input.RadialDir != 0 || _pressureLevel > 0.08f;

    public string DetectedPattern => _detectedPattern;
    public float FlowQuality => _flowQuality;
    public float BreathSyncScore => _breathSyncScore;
    public float BreathBpm => _currentBreathBpm;
    public float StreamRadius => _streamRadius;
    public float PressureLevel => _pressureLevel;
    public int FlowDirection => _flowDirection;
    public float AngularVelocity => _angularVelocity;
    public int CompletedLoops => _completedLoops;
    /// <summary>Recent Expand↔Contract amplitude (0..~0.8). High = Ravenous pump; low + outer = Aspect soak.</summary>
    public float RecentRadialSwing => MathF.Max(0f, _recentMaxRadius - _recentMinRadius);

    public static (float BaseBpm, float MinPressure, float MaxPressure) GetPatternTargets(string pattern)
    {
        var p = GetPatternProfile(pattern);
        return (p.BaseBpm, p.TargetPressureMin, p.TargetPressureMax);
    }

    /// <summary>
    /// Selects the player's target cycling pattern (e.g., from the Character Window picker or core switch).
    /// Immediately updates the Breath metronome BPM and Pressure sweet-spot range so switching cycling
    /// types visibly changes breath timing right away.
    /// </summary>
    public void SelectPreferredPattern(string? pattern)
    {
        var key = !string.IsNullOrWhiteSpace(pattern) && Profiles.ContainsKey(pattern.Trim())
            ? Profiles.Keys.First(k => string.Equals(k, pattern.Trim(), StringComparison.OrdinalIgnoreCase))
            : CyclingTechniques.Balanced;

        _preferredPattern = key;
        _selectionOverrideActive = true;
        var profile = GetPatternProfile(key);
        _detectedPattern = key;
        _currentBreathBpm = Math.Clamp(profile.BaseBpm + _personalBpmOffset, 14f, 90f);

        // Align spin with the technique's preferred rotation (Ravenous / Wheel / Filter prefer CCW).
        var preferredDir = profile.PreferredFlowDirection >= 0 ? 1 : -1;
        if (_flowDirection != preferredDir)
        {
            _flowDirection = preferredDir;
            _input = _input with { FlowDirection = _flowDirection };
            _angularVelocity *= -0.45f;
        }
    }

    /// <summary>
    /// Updates the remembered preferred pattern without forcing an idle jump (used while actively cycling).
    /// </summary>
    public void SyncPreferredPattern(string pattern)
    {
        if (!string.IsNullOrWhiteSpace(pattern) && Profiles.ContainsKey(pattern))
        {
            _preferredPattern = pattern;
        }
    }

    /// <summary>
    /// Updates held circulatory controls (Pressure, optional FlowDirection override, Expand/Contract).
    /// Passing <c>FlowDirection = 0</c> preserves the player's current persistent rotation direction.
    /// </summary>
    public void SetControl(CyclingControlInput input)
    {
        if (input.FlowDirection != 0)
        {
            _flowDirection = Math.Sign(input.FlowDirection);
        }

        var clamped = new CyclingControlInput(
            Pressure: input.Pressure,
            FlowDirection: _flowDirection,
            RadialDir: Math.Clamp(input.RadialDir, -1, 1));

        _input = clamped;
        if (clamped.Pressure || clamped.RadialDir != 0)
        {
            _selectionOverrideActive = false;
            _inactivityTimer = ActiveInactivityTimeoutSeconds;
        }
    }

    /// <summary>
    /// Flips the persistent circulatory flow direction between Clockwise (+1) and Counter-Clockwise (-1).
    /// Both Pressure and Breath immediately follow the new direction.
    /// </summary>
    public int ToggleFlowDirection()
    {
        _flowDirection = -_flowDirection;
        _input = _input with { FlowDirection = _flowDirection };
        _selectionOverrideActive = false;
        _inactivityTimer = ActiveInactivityTimeoutSeconds;
        // Gently reverse existing angular momentum so the visual swap feels crisp and responsive.
        _angularVelocity *= -0.45f;
        return _flowDirection;
    }

    /// <summary>
    /// Clears all held circulatory controls (e.g., when closing the Character Window or suffering Channel Burn).
    /// </summary>
    public void ResetControls()
    {
        _input = new CyclingControlInput(false, _flowDirection, 0);
        _inactivityTimer = 0f;
        _pressureLevel = 0f;
        _angularVelocity = 0f;
        _flowQuality = 0f;
    }

    /// <summary>
    /// Evaluates a rhythmic Breath press against the current pattern's <see cref="BreathPhase"/> beat,
    /// always surging forward in the player's persistent <see cref="FlowDirection"/>.
    /// Returns extra strain penalty (0 on Perfect/Good, small hiccup if off-beat).
    /// </summary>
    public float TriggerBreathPulse()
    {
        _inactivityTimer = ActiveInactivityTimeoutSeconds;

        if (_breathCooldown > 0f)
        {
            _breathSyncScore = MathF.Max(0f, _breathSyncScore - 0.14f);
            _lastBreathRating = "Rushed";
            return 0.4f;
        }

        _breathCooldown = BreathCooldownSeconds;

        // Beat peak is at phase 0.0 / 1.0.
        var beatErr = MathF.Min(_breathPhase, 1f - _breathPhase);
        var surgeDir = _flowDirection; // Always respects persistent CW/CCW direction!

        if (beatErr <= 0.16f)
        {
            _breathSyncScore = MathF.Min(1f, _breathSyncScore + 0.52f);
            _angularVelocity = Math.Clamp(_angularVelocity + surgeDir * 2.1f, -5.5f, 5.5f);
            _lastBreathRating = "Perfect!";
            return 0f;
        }

        if (beatErr <= 0.28f)
        {
            _breathSyncScore = MathF.Min(1f, _breathSyncScore + 0.30f);
            _angularVelocity = Math.Clamp(_angularVelocity + surgeDir * 1.25f, -5.5f, 5.5f);
            _lastBreathRating = "Good";
            return 0f;
        }

        _breathSyncScore = MathF.Max(0f, _breathSyncScore - 0.18f);
        _lastBreathRating = "Off-Beat";
        return 0.5f;
    }

    /// <summary>
    /// Advances the circulatory stream physics, continuous Pressure gauge, and pattern-specific Breath tempo
    /// by one simulation tick. Returns whether a full 360-degree loop completed and any overpressure strain.
    /// </summary>
    public (bool LoopCompleted, float ExtraTurbulenceStrain) Step(float dt)
    {
        // 1. Update continuous Pressure gauge (rises while holding Pressure, decays naturally when released).
        if (_input.Pressure)
        {
            _pressureLevel = MathF.Min(1f, _pressureLevel + PressureRisePerSecond * dt);
        }
        else if (_pressureLevel > 0f)
        {
            _pressureLevel = MathF.Max(0f, _pressureLevel - PressureDecayPerSecond * dt);
        }

        // 2. Expand / Contract radial depth.
        if (_input.RadialDir != 0)
        {
            _streamRadius = Math.Clamp(_streamRadius + _input.RadialDir * RadialSpeedPerSecond * dt, MinRadius, MaxRadius);
        }

        // Track recent radial min/max with smooth envelope decay so Expand <-> Contract pumping
        // (Ravenous Draw) never hits an abrupt window-reset cliff and settles cleanly once steady.
        const float envelopeDecayPerSecond = 0.14f;
        _recentMinRadius = MathF.Min(_streamRadius, _recentMinRadius + envelopeDecayPerSecond * dt);
        _recentMaxRadius = MathF.Max(_streamRadius, _recentMaxRadius - envelopeDecayPerSecond * dt);

        // 3. Classify active pattern when circulating (or keep the player's selected pattern when idle)
        //    and adapt Breath tempo crisply to that pattern's rhythm!
        _detectedPattern = (IsManualActive && !_selectionOverrideActive) ? ClassifyPattern() : _preferredPattern;
        var profile = GetPatternProfile(_detectedPattern);
        var targetBpm = Math.Clamp(profile.BaseBpm + _personalBpmOffset, 14f, 90f);
        _currentBreathBpm += (targetBpm - _currentBreathBpm) * MathF.Min(1f, dt * 10f);

        // Advance Breath metronome at the active pattern's tempo.
        _breathPhase = (_breathPhase + dt * (_currentBreathBpm / 60f)) % 1f;
        if (_breathCooldown > 0f)
        {
            _breathCooldown = MathF.Max(0f, _breathCooldown - dt);
        }

        if (_input.Pressure || _input.RadialDir != 0 || _pressureLevel > 0.08f)
        {
            _inactivityTimer = ActiveInactivityTimeoutSeconds;
        }
        else if (_inactivityTimer > 0f)
        {
            _inactivityTimer = MathF.Max(0f, _inactivityTimer - dt);
        }

        // Scale BreathSync decay proportionally to the breath tempo so slow 18 BPM patterns don't punish slow breaths!
        var breathDecayRate = 0.12f * (_currentBreathBpm / 56f);
        _breathSyncScore = MathF.Max(0f, _breathSyncScore - breathDecayRate * dt);

        // 4. Evaluate Pressure Intensity relative to the pattern's target sweet spot [Min..Max].
        float pressureScore;
        float extraOverpressureStrain = 0f;

        if (_pressureLevel >= profile.TargetPressureMin && _pressureLevel <= profile.TargetPressureMax)
        {
            pressureScore = 1.0f;
        }
        else if (_pressureLevel < profile.TargetPressureMin)
        {
            var ratio = profile.TargetPressureMin > 0.01f ? _pressureLevel / profile.TargetPressureMin : 0f;
            pressureScore = Math.Clamp(ratio, 0f, 1f);
        }
        else
        {
            // Over-pressuring above the pattern's sweet spot adds extra Channel Strain and slightly degrades smoothness.
            var excess = _pressureLevel - profile.TargetPressureMax;
            pressureScore = Math.Clamp(1f - excess * 1.1f, 0.55f, 0.95f);
            extraOverpressureStrain = (excess / 0.25f) * 2.0f * dt;
        }

        // 5. Continuous Pressure drives Madra around the circulatory ring in the persistent _flowDirection!
        if (_pressureLevel > 0.04f)
        {
            var driveTorque = (1.6f + _pressureLevel * 4.2f) * (0.65f + 0.65f * _breathSyncScore);
            _angularVelocity += _flowDirection * driveTorque * dt;
        }

        var drag = IsManualActive ? 1.45f : 3.2f;
        _angularVelocity *= MathF.Max(0f, 1f - drag * dt);
        _angularVelocity = Math.Clamp(_angularVelocity, -5.5f, 5.5f);
        if (MathF.Abs(_angularVelocity) < 0.02f)
        {
            _angularVelocity = 0f;
        }

        // 6. Integrate orbital angle and count completed 360-degree circulatory loops.
        var deltaAngle = _angularVelocity * dt;
        _streamAngle = (_streamAngle + deltaAngle) % MathF.Tau;
        if (_streamAngle < 0f)
        {
            _streamAngle += MathF.Tau;
        }

        var loopCompleted = false;
        _accumulatedAngle += MathF.Abs(deltaAngle);
        if (_accumulatedAngle >= MathF.Tau)
        {
            _accumulatedAngle -= MathF.Tau;
            _completedLoops++;
            loopCompleted = true;
        }

        // 7. Compute FlowQuality (0..1.5): pressure sweet spot + on-beat Breath + smooth speed,
        //    scaled by whether spin matches the *active/preferred* technique's PreferredFlowDirection.
        var speedFactor = Math.Clamp(MathF.Abs(_angularVelocity) / 2.4f, 0f, 1.05f);
        if (!IsManualActive && speedFactor < 0.06f)
        {
            _flowQuality = 0f;
        }
        else
        {
            var dirScore = ResolveDirectionMatchScore(_detectedPattern);
            var rawQuality = speedFactor * (0.35f + 0.65f * pressureScore) * (0.60f + 0.85f * _breathSyncScore) * dirScore;
            _flowQuality = Math.Clamp(rawQuality, 0f, 1.50f);
        }

        return (loopCompleted, extraOverpressureStrain);
    }

    /// <summary>
    /// 1 when spinning the technique's preferred way; soft penalty when opposing
    /// (so Ravenous CCW scores, CW Ravenous does not — and vice versa for Aspect CW).
    /// </summary>
    private float ResolveDirectionMatchScore(string pattern)
    {
        var preferredDir = GetPreferredFlowDirection(pattern);
        if (Math.Sign(_flowDirection) == preferredDir)
        {
            return 1f;
        }

        // Strong patterns that care about spin (Ravenous / Wheel / Filter / Aspect) punish harder.
        return pattern is CyclingTechniques.RavenousDraw
            or CyclingTechniques.AspectImprint
            or CyclingTechniques.PurificationWheel
            or CyclingTechniques.RefiningFilter
            ? 0.42f
            : 0.78f;
    }

    public static int GetPreferredFlowDirection(string? pattern)
    {
        var profile = GetPatternProfile(
            !string.IsNullOrWhiteSpace(pattern) ? pattern.Trim() : CyclingTechniques.Balanced);
        return profile.PreferredFlowDirection >= 0 ? 1 : -1;
    }

    private string ClassifyPattern()
    {
        var isCounterClockwise = _flowDirection < 0;
        var radialSwing = _recentMaxRadius - _recentMinRadius;
        var preferredDir = GetPreferredFlowDirection(_preferredPattern);
        var matchesPreferredDir = Math.Sign(_flowDirection) == preferredDir;

        // 1. Tight contracted inner circle -> Core Focus / Compression!
        if (_streamRadius <= 0.36f && radialSwing < 0.28f)
        {
            return "Focus";
        }

        // 2. Stick to the player's selected technique when spinning its preferred way and motion fits.
        //    Fixes Ravenous CCW being stolen by the generic CCW→Wheel/Filter rule between pump strokes.
        if (matchesPreferredDir && TryMatchPreferredMotion(_preferredPattern, radialSwing))
        {
            return _preferredPattern;
        }

        // 3. Active Expand <-> Contract pumping wave -> Ravenous Draw (frantic external pull)!
        //    Only when spinning Ravenous' preferred direction (CCW), so CW pumps don't false-trigger it.
        if (Math.Sign(_flowDirection) == GetPreferredFlowDirection(CyclingTechniques.RavenousDraw) &&
            radialSwing >= 0.30f &&
            _recentMaxRadius >= 0.68f &&
            _recentMinRadius <= 0.46f)
        {
            return CyclingTechniques.RavenousDraw;
        }

        // 4. Sustained wide outer perimeter orbit (stable, not pumping) -> Aspect Imprint soak!
        //    Requires Aspect's preferred spin (CW) so CCW outer orbits stay Wheel/Filter discovery.
        if (Math.Sign(_flowDirection) == GetPreferredFlowDirection(CyclingTechniques.AspectImprint) &&
            _streamRadius >= 0.74f &&
            radialSwing < 0.22f)
        {
            return CyclingTechniques.AspectImprint;
        }

        // 5. Counter-clockwise paths: inner-mid = Purification Wheel, mid-outer = Refining Filter.
        if (isCounterClockwise)
        {
            return _streamRadius < 0.58f
                ? CyclingTechniques.PurificationWheel
                : CyclingTechniques.RefiningFilter;
        }

        // 6. Clockwise low gentle pressure in mid-ring -> Still Water (low strain)!
        if (_pressureLevel > 0.05f && _pressureLevel <= 0.37f && _streamRadius >= 0.40f && _streamRadius <= 0.72f)
        {
            return CyclingTechniques.StillWater;
        }

        // 7. Clockwise inner-mid -> Core Wellspring; mid-ring -> Balanced Cycle.
        return _streamRadius < 0.54f
            ? CyclingTechniques.Wellspring
            : CyclingTechniques.Balanced;
    }

    /// <summary>
    /// Soft kinematic match for the selected technique so preferred-direction cycling
    /// keeps scoring against that technique instead of a neighbor pattern.
    /// </summary>
    private bool TryMatchPreferredMotion(string preferred, float radialSwing)
    {
        if (string.Equals(preferred, CyclingTechniques.RavenousDraw, StringComparison.OrdinalIgnoreCase))
        {
            // Full pump OR lingering Expand↔Contract envelope (between strokes).
            return radialSwing >= 0.18f && _recentMaxRadius >= 0.55f;
        }

        if (string.Equals(preferred, CyclingTechniques.AspectImprint, StringComparison.OrdinalIgnoreCase))
        {
            return _streamRadius >= 0.68f && radialSwing < 0.28f;
        }

        if (string.Equals(preferred, CyclingTechniques.PurificationWheel, StringComparison.OrdinalIgnoreCase))
        {
            return _streamRadius >= 0.36f && _streamRadius < 0.58f && radialSwing < 0.28f;
        }

        if (string.Equals(preferred, CyclingTechniques.RefiningFilter, StringComparison.OrdinalIgnoreCase))
        {
            return _streamRadius >= 0.58f && _streamRadius < 0.86f && radialSwing < 0.28f;
        }

        if (string.Equals(preferred, CyclingTechniques.StillWater, StringComparison.OrdinalIgnoreCase))
        {
            return _pressureLevel > 0.05f &&
                   _pressureLevel <= 0.40f &&
                   _streamRadius >= 0.40f &&
                   _streamRadius <= 0.72f;
        }

        if (string.Equals(preferred, CyclingTechniques.Wellspring, StringComparison.OrdinalIgnoreCase))
        {
            return _streamRadius < 0.54f && radialSwing < 0.28f;
        }

        if (string.Equals(preferred, CyclingTechniques.Balanced, StringComparison.OrdinalIgnoreCase))
        {
            return _streamRadius >= 0.54f && _streamRadius < 0.74f && radialSwing < 0.28f;
        }

        return false;
    }

    private static PatternProfile GetPatternProfile(string pattern) =>
        Profiles.TryGetValue(pattern, out var p) ? p : Profiles[CyclingTechniques.Balanced];

    public CyclingFlowSnapshot ToSnapshot()
    {
        var profile = GetPatternProfile(_detectedPattern);
        var inZone = _pressureLevel >= profile.TargetPressureMin && _pressureLevel <= profile.TargetPressureMax;

        return new CyclingFlowSnapshot(
            IsManualActive: IsManualActive,
            StreamAngle: MathF.Round(_streamAngle, 3),
            AngularVelocity: MathF.Round(_angularVelocity, 2),
            StreamRadius: MathF.Round(_streamRadius, 3),
            PressureLevel: MathF.Round(_pressureLevel, 3),
            TargetPressureMin: profile.TargetPressureMin,
            TargetPressureMax: profile.TargetPressureMax,
            IsPressureInZone: inZone,
            BreathPhase: MathF.Round(_breathPhase, 3),
            BreathBpm: MathF.Round(_currentBreathBpm, 1),
            BreathSyncScore: MathF.Round(_breathSyncScore, 2),
            LastBreathRating: _lastBreathRating,
            FlowQuality: MathF.Round(_flowQuality, 2),
            DetectedPattern: _detectedPattern,
            CompletedLoops: _completedLoops,
            PressureActive: _input.Pressure,
            FlowDirection: _flowDirection,
            RadialDir: _input.RadialDir);
    }
}
