using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Pure-geometry analyzer that classifies a player-drawn Paper Doll path into Striker, Enforcer,
/// Forger, or Ruler, identifies body targets or forged shapes, and scores personal harmonic fit
/// against the character's <see cref="PersonalPathSignature"/>.
/// </summary>
public static class TechniquePathAnalyzer
{
    public const int MinPoints = 5;
    public const int MaxAnalysisPoints = 128;
    public const float MinPathLength = 0.32f;

    /// <summary>
    /// Classifies a player-drawn Paper Doll path and computes its weaving parameters, resolved aspect
    /// (for single or multi-element cores), and personal resonance fit.
    /// </summary>
    public static TechniquePathAnalysis Analyze(
        IReadOnlyList<PathPoint> rawPoints,
        string coreAspect,
        PersonalPathSignature signature,
        string? explicitName = null,
        IReadOnlyList<string>? ownedCoreAspects = null)
    {
        var fallbackAspect = AuraAspects.Normalize(coreAspect);
        var allowedAspects = BuildAllowedAspectList(fallbackAspect, ownedCoreAspects);
        var points = PlayerTechnique.ResampleUniformByArcLength(rawPoints, MaxAnalysisPoints);

        if (points.Count < MinPoints)
        {
            return Invalid("Draw a longer Madra path on the Paper Doll first.");
        }

        var totalLength = ComputeLength(points);
        if (totalLength < MinPathLength)
        {
            return Invalid("Path is too short—trace from your core along a limb, loop a body part, or shape Madra outside the body.");
        }

        int coreCount = 0;
        int torsoCount = 0;
        int headCount = 0;
        int armCount = 0;
        int legCount = 0;
        int externalCount = 0;

        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        float maxRadius = 0f;
        float minRadius = float.MaxValue;

        foreach (var p in points)
        {
            if (p.X < minX) minX = p.X;
            if (p.X > maxX) maxX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.Y > maxY) maxY = p.Y;

            var r = MathF.Sqrt(p.X * p.X + p.Y * p.Y);
            if (r > maxRadius) maxRadius = r;
            if (r < minRadius) minRadius = r;

            switch (ClassifyBodyRegion(p))
            {
                case BodyRegion.Core: coreCount++; break;
                case BodyRegion.Torso: torsoCount++; break;
                case BodyRegion.Head: headCount++; break;
                case BodyRegion.Arm: armCount++; break;
                case BodyRegion.Leg: legCount++; break;
                case BodyRegion.External: externalCount++; break;
            }
        }

        float n = points.Count;
        float externalRatio = externalCount / n;
        float armRatio = armCount / n;
        float legRatio = legCount / n;
        float torsoCoreRatio = (torsoCount + coreCount) / n;

        var (signedTurn, absTurn, inflections) = ComputeAngularMetrics(points);
        var spanX = maxX - minX;
        var spanY = maxY - minY;
        var maxSpan = MathF.Max(spanX, spanY);
        var minSpan = MathF.Min(spanX, spanY);
        var aspectRatio = maxSpan > 0.01f ? minSpan / maxSpan : 0f;

        // Check whether the external segment (or overall stroke) closes back on itself.
        var startEndDist = Distance(points[0], points[^1]);
        var isClosed = startEndDist <= MathF.Max(0.28f, maxSpan * 0.34f);

        // External subset metrics for Forger shape detection
        var extPoints = points.Where(p => ClassifyBodyRegion(p) == BodyRegion.External).ToList();
        float extClosure = extPoints.Count >= 4 ? Distance(extPoints[0], extPoints[^1]) : 99f;
        float extSpanX = extPoints.Count >= 2 ? extPoints.Max(p => p.X) - extPoints.Min(p => p.X) : 0f;
        float extSpanY = extPoints.Count >= 2 ? extPoints.Max(p => p.Y) - extPoints.Min(p => p.Y) : 0f;
        float extMaxSpan = MathF.Max(extSpanX, extSpanY);
        float extMinSpan = MathF.Min(extSpanX, extSpanY);
        float extAspectRatio = extMaxSpan > 0.01f ? extMinSpan / extMaxSpan : 0f;
        bool extClosed = extPoints.Count >= 6 && extClosure <= MathF.Max(0.32f, extMaxSpan * 0.42f);

        // --- 4-Type Sacred Arts Path Classification ---
        string techniqueType;
        string enforcerTarget = EnforcerTargets.None;
        string forgerShape = ForgerShapes.None;

        // 1. RULER: Intricate external aura-commanding sigil spanning widely around the body or with high complexity
        bool isIntricateRuler =
            externalRatio >= 0.45f &&
            ((maxSpan >= 1.45f && absTurn >= 1.45f * MathF.Tau) ||
             absTurn >= 1.95f * MathF.Tau ||
             (inflections >= 5 && maxSpan >= 1.25f));

        if (isIntricateRuler)
        {
            techniqueType = TechniqueTypes.Ruler;
        }
        // 2. FORGER: Leaves the body into external space to sculpt a distinct shape (Blade, Shield, or Orb)
        else if (externalRatio >= 0.38f || (extPoints.Count >= 6 && maxRadius >= 0.86f && armRatio < 0.42f))
        {
            techniqueType = TechniqueTypes.Forger;
            if (extAspectRatio < 0.42f)
            {
                forgerShape = ForgerShapes.Blade;
            }
            else if (extClosed || absTurn >= 0.78f * MathF.Tau)
            {
                forgerShape = extMaxSpan >= 0.56f ? ForgerShapes.Shield : ForgerShapes.Orb;
            }
            else
            {
                forgerShape = ForgerShapes.Orb;
            }
        }
        // 3. ENFORCER: Loops or coils around legs, arms, or full body
        else if (absTurn >= 0.82f * MathF.Tau || (isClosed && totalLength >= 0.95f))
        {
            techniqueType = TechniqueTypes.Enforcer;
            if (legRatio >= 0.32f && legRatio >= armRatio)
            {
                enforcerTarget = EnforcerTargets.Legs;
            }
            else if (armRatio >= 0.32f && armRatio > legRatio)
            {
                enforcerTarget = EnforcerTargets.Arms;
            }
            else
            {
                enforcerTarget = EnforcerTargets.FullBody;
            }
        }
        // 4. STRIKER: Channels outward down the arm(s)/head/limbs to project Madra forward
        else
        {
            techniqueType = TechniqueTypes.Striker;
        }

        // Resolve which of the core's owned affinities best matches the drawn path silhouette!
        // For multi-element cores (e.g. Fire + Sword), tracing Dragon's Breath resolves Fire while tracing
        // Rippling Sword resolves Sword automatically.
        var (resolvedAspect, matchedBlueprint, blueprintSimilarity) = ResolveAspectFromPath(
            points,
            techniqueType,
            fallbackAspect,
            allowedAspects,
            signature);

        // Compute Personal Resonance Fit (58..100%) comparing path topology & curvature to this player's PersonalPathSignature.
        var resonanceFit = ComputePersonalResonanceFit(
            points,
            techniqueType,
            signedTurn,
            minRadius,
            signature,
            blueprintSimilarity);

        // Weaving rhythm & pressure sweet-spot per technique type (shifted slightly by PersonalPathSignature).
        var (baseBpm, basePMin, basePMax, baseCost, baseStrain) = techniqueType switch
        {
            TechniqueTypes.Striker => (58f, 0.62f, 0.88f, 16f, 10f),
            TechniqueTypes.Enforcer => (42f, 0.44f, 0.70f, 14f, 8f),
            TechniqueTypes.Forger => (30f, 0.52f, 0.76f, 22f, 12f),
            TechniqueTypes.Ruler => (22f, 0.68f, 0.92f, 20f, 15f),
            _ => (50f, 0.48f, 0.74f, 16f, 10f)
        };

        var requiredBpm = MathF.Round(Math.Clamp(baseBpm + signature.BpmOffset, 16f, 76f), 1);
        var pMin = MathF.Round(Math.Clamp(basePMin + signature.PressureBias, 0.15f, 0.80f), 2);
        var pMax = MathF.Round(Math.Clamp(basePMax + signature.PressureBias, pMin + 0.16f, 0.96f), 2);
        var preferredDir = MathF.Abs(signedTurn) >= 1.2f ? Math.Sign(signedTurn) : signature.PreferredFlowDirection;
        var requiresAura = techniqueType == TechniqueTypes.Ruler;
        var powerMult = MathF.Round(0.85f + (resonanceFit / 100f) * 0.45f, 2);

        // Slightly more intricate/longer paths cost a touch more Madra for higher potency.
        var lengthScale = Math.Clamp(totalLength / 1.8f, 0.85f, 1.35f);
        var madraCost = MathF.Round(baseCost * lengthScale, 1);
        var strainCost = MathF.Round(baseStrain * lengthScale, 1);

        var suggestedName = !string.IsNullOrWhiteSpace(explicitName)
            ? explicitName.Trim()
            : matchedBlueprint is not null &&
              string.Equals(matchedBlueprint.Aspect, resolvedAspect, StringComparison.OrdinalIgnoreCase) &&
              string.Equals(matchedBlueprint.EnforcerTarget, enforcerTarget, StringComparison.OrdinalIgnoreCase) &&
              string.Equals(matchedBlueprint.ForgerShape, forgerShape, StringComparison.OrdinalIgnoreCase)
                ? matchedBlueprint.Name
                : SuggestLoreName(resolvedAspect, techniqueType, enforcerTarget, forgerShape);

        var summary = BuildEffectSummary(resolvedAspect, techniqueType, enforcerTarget, forgerShape, requiresAura);

        string? warning = null;
        if (requiresAura && string.Equals(resolvedAspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase))
        {
            warning = "Pure Madra has no matching Vital Aura in the world—Ruler techniques require an elemental aspect & ambient aura!";
        }
        else if (armRatio < 0.12f && techniqueType == TechniqueTypes.Striker && headCount == 0 && legCount == 0)
        {
            warning = "Tip: Extend your Striker path down an arm/hand, head, or leg for higher personal resonance.";
        }

        return new TechniquePathAnalysis(
            IsValid: true,
            TechniqueType: techniqueType,
            ResolvedAspect: resolvedAspect,
            EnforcerTarget: enforcerTarget,
            ForgerShape: forgerShape,
            SuggestedName: suggestedName,
            EffectSummary: summary,
            ResonanceFit: MathF.Round(resonanceFit, 1),
            RequiredBpm: requiredBpm,
            TargetPressureMin: pMin,
            TargetPressureMax: pMax,
            PreferredDirection: preferredDir,
            RequiresAmbientAura: requiresAura,
            EstimatedMadraCost: madraCost,
            EstimatedStrainCost: strainCost,
            PowerMultiplier: powerMult,
            ValidationMessage: warning);
    }

    private enum BodyRegion { Core, Torso, Head, Arm, Leg, External }

    private static BodyRegion ClassifyBodyRegion(PathPoint p)
    {
        var r = MathF.Sqrt(p.X * p.X + p.Y * p.Y);
        if (r <= 0.22f)
        {
            return BodyRegion.Core;
        }

        // Head circle centered around (0, -0.96), radius ~0.24
        var dxHead = p.X;
        var dyHead = p.Y + 0.96f;
        if (dxHead * dxHead + dyHead * dyHead <= 0.26f * 0.26f)
        {
            return BodyRegion.Head;
        }

        // Left / Right Arms extending diagonally from shoulders (-0.34, -0.52) -> (-0.74, +0.18)
        var absX = MathF.Abs(p.X);
        if (absX >= 0.31f && absX <= 0.80f && p.Y >= -0.62f && p.Y <= 0.26f)
        {
            // Check proximity to arm line segment
            var expectedArmY = -0.56f + ((absX - 0.32f) / 0.44f) * 0.72f;
            if (MathF.Abs(p.Y - expectedArmY) <= 0.26f)
            {
                return BodyRegion.Arm;
            }
        }

        // Torso box
        if (absX <= 0.34f && p.Y >= -0.66f && p.Y <= 0.42f)
        {
            return BodyRegion.Torso;
        }

        // Legs extending downward from hips to y = +1.14
        if (absX <= 0.38f && p.Y > 0.42f && p.Y <= 1.18f)
        {
            return BodyRegion.Leg;
        }

        return BodyRegion.External;
    }

    private static IReadOnlyList<string> BuildAllowedAspectList(string fallbackAspect, IReadOnlyList<string>? ownedCoreAspects)
    {
        var list = new List<string>();
        if (ownedCoreAspects is not null)
        {
            foreach (var aspect in ownedCoreAspects)
            {
                if (!AuraAspects.IsValid(aspect)) continue;
                var norm = AuraAspects.Normalize(aspect);
                if (!list.Contains(norm, StringComparer.OrdinalIgnoreCase))
                {
                    list.Add(norm);
                }
            }
        }

        if (!list.Contains(fallbackAspect, StringComparer.OrdinalIgnoreCase))
        {
            list.Insert(0, fallbackAspect);
        }

        return list;
    }

    private static (string ResolvedAspect, TechniqueBlueprint? MatchedBlueprint, float Similarity) ResolveAspectFromPath(
        IReadOnlyList<PathPoint> drawnPoints,
        string techniqueType,
        string fallbackAspect,
        IReadOnlyList<string> allowedAspects,
        PersonalPathSignature signature)
    {
        // For Ruler paths, Pure has no Vital Aura, so prefer the first elemental aspect in the core as fallback.
        var defaultAspect = fallbackAspect;
        if (string.Equals(techniqueType, TechniqueTypes.Ruler, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(defaultAspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase))
        {
            var firstElemental = allowedAspects.FirstOrDefault(a =>
                !string.Equals(a, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(firstElemental))
            {
                defaultAspect = firstElemental;
            }
        }

        var candidates = TechniqueCatalog.GetPersonalizedForAspects(allowedAspects, signature)
            .Where(b => string.Equals(b.TechniqueType, techniqueType, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (candidates.Count == 0)
        {
            return (defaultAspect, null, 0f);
        }

        const int compareSamples = 32;
        var drawnSample = SampleFixedCountByArcLength(drawnPoints, compareSamples);

        TechniqueBlueprint? bestBp = null;
        float bestDist = float.MaxValue;

        foreach (var bp in candidates)
        {
            var bpSample = SampleFixedCountByArcLength(bp.CanonicalPoints, compareSamples);
            if (bpSample.Count != compareSamples) continue;

            // Compare forward curve distance and slightly penalized reverse curve distance
            // (so tracing a path backwards still recognizes the right affinity if clearly matched).
            float forwardDist = 0f;
            float reverseDist = 0f;
            for (var i = 0; i < compareSamples; i++)
            {
                forwardDist += Distance(drawnSample[i], bpSample[i]);
                reverseDist += Distance(drawnSample[i], bpSample[compareSamples - 1 - i]);
            }

            forwardDist /= compareSamples;
            reverseDist = (reverseDist / compareSamples) * 1.12f;
            var dist = MathF.Min(forwardDist, reverseDist);

            if (dist < bestDist)
            {
                bestDist = dist;
                bestBp = bp;
            }
        }

        // Convert average normalized distance into a 0..1 similarity score.
        var similarity = Math.Clamp(1f - bestDist / 0.55f, 0f, 1f);
        if (bestBp is not null && bestDist <= 0.44f)
        {
            return (bestBp.Aspect, bestBp, similarity);
        }

        return (defaultAspect, null, similarity);
    }

    private static List<PathPoint> SampleFixedCountByArcLength(IReadOnlyList<PathPoint> pts, int count)
    {
        if (pts.Count == 0) return new List<PathPoint>();
        if (pts.Count == 1) return Enumerable.Repeat(pts[0], count).ToList();

        var cumLen = new float[pts.Count];
        float total = 0f;
        for (var i = 1; i < pts.Count; i++)
        {
            total += Distance(pts[i - 1], pts[i]);
            cumLen[i] = total;
        }

        if (total <= 0.0001f)
        {
            return Enumerable.Repeat(pts[0], count).ToList();
        }

        var result = new List<PathPoint>(count) { pts[0] };
        int seg = 1;
        for (var i = 1; i < count - 1; i++)
        {
            var target = (i / (float)(count - 1)) * total;
            while (seg < pts.Count - 1 && cumLen[seg] < target)
            {
                seg++;
            }

            var prev = cumLen[seg - 1];
            var len = MathF.Max(0.00001f, cumLen[seg] - prev);
            var t = Math.Clamp((target - prev) / len, 0f, 1f);
            result.Add(new PathPoint(
                pts[seg - 1].X + (pts[seg].X - pts[seg - 1].X) * t,
                pts[seg - 1].Y + (pts[seg].Y - pts[seg - 1].Y) * t));
        }

        result.Add(pts[^1]);
        return result;
    }

    private static float ComputePersonalResonanceFit(
        IReadOnlyList<PathPoint> points,
        string techniqueType,
        float signedTurn,
        float minRadius,
        PersonalPathSignature sig,
        float blueprintSimilarity)
    {
        float score = 68f;

        // Reward anchoring the path near the character's core (proper Sacred Arts channel origin).
        if (minRadius <= 0.28f)
        {
            score += 9f;
        }
        else if (minRadius <= 0.44f)
        {
            score += 4f;
        }

        // Reward aligning flow direction with this character's natural PersonalPathSignature bias.
        if (MathF.Abs(signedTurn) >= 0.8f && Math.Sign(signedTurn) == sig.PreferredFlowDirection)
        {
            score += 6f;
        }

        // Reward closely tracing one of this character's personalized Madra paths.
        score += Math.Clamp(blueprintSimilarity * 10f, 0f, 10f);

        // Evaluate personal anatomical harmonic alignment (subtle offset match unique to this character's ResonanceSeed).
        float avgX = points.Average(p => p.X);
        float avgY = points.Average(p => p.Y);
        float targetX = techniqueType switch
        {
            TechniqueTypes.Forger or TechniqueTypes.Ruler => sig.ExternalBiasX * 3.5f,
            TechniqueTypes.Striker => sig.ArmBiasX * 4.0f,
            _ => sig.LegBiasX * 2.5f
        };
        float targetY = techniqueType switch
        {
            TechniqueTypes.Forger or TechniqueTypes.Ruler => sig.ExternalBiasY * 3.5f,
            _ => sig.TorsoBiasY * 4.0f
        };

        var harmonicDist = MathF.Sqrt((avgX - targetX) * (avgX - targetX) + (avgY - targetY) * (avgY - targetY));
        score += Math.Clamp(11f - harmonicDist * 8f, 0f, 11f);

        return Math.Clamp(score, 58f, 100f);
    }

    private static (float SignedTurn, float AbsTurn, int Inflections) ComputeAngularMetrics(IReadOnlyList<PathPoint> points)
    {
        float signedTurn = 0f;
        float absTurn = 0f;
        int inflections = 0;
        int prevSign = 0;

        for (var i = 1; i < points.Count - 1; i++)
        {
            var ax = points[i].X - points[i - 1].X;
            var ay = points[i].Y - points[i - 1].Y;
            var bx = points[i + 1].X - points[i].X;
            var by = points[i + 1].Y - points[i].Y;
            var lenA = MathF.Sqrt(ax * ax + ay * ay);
            var lenB = MathF.Sqrt(bx * bx + by * by);
            if (lenA < 0.015f || lenB < 0.015f)
            {
                continue;
            }

            var cross = (ax * by - ay * bx) / (lenA * lenB);
            var dot = Math.Clamp((ax * bx + ay * by) / (lenA * lenB), -1f, 1f);
            var angle = MathF.Atan2(cross, dot);

            signedTurn += angle;
            absTurn += MathF.Abs(angle);

            if (MathF.Abs(angle) >= 0.38f)
            {
                var sign = Math.Sign(angle);
                if (prevSign != 0 && sign != prevSign)
                {
                    inflections++;
                }
                prevSign = sign;
            }
        }

        return (signedTurn, absTurn, inflections);
    }

    private static float ComputeLength(IReadOnlyList<PathPoint> points)
    {
        float len = 0f;
        for (var i = 1; i < points.Count; i++)
        {
            len += Distance(points[i - 1], points[i]);
        }
        return len;
    }

    private static float Distance(PathPoint a, PathPoint b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static string SuggestLoreName(string aspect, string type, string enforcerTarget, string forgerShape) =>
        (aspect, type, enforcerTarget, forgerShape) switch
        {
            (AuraAspects.Pure, TechniqueTypes.Striker, _, _) => "Empty Palm",
            (AuraAspects.Pure, TechniqueTypes.Enforcer, EnforcerTargets.Legs, _) => "Flowing Spirit Step",
            (AuraAspects.Pure, TechniqueTypes.Enforcer, EnforcerTargets.Arms, _) => "Pure Impact Grip",
            (AuraAspects.Pure, TechniqueTypes.Enforcer, _, _) => "Soul Cloak",
            (AuraAspects.Pure, TechniqueTypes.Forger, _, ForgerShapes.Blade) => "Forged Pure Edge",
            (AuraAspects.Pure, TechniqueTypes.Forger, _, ForgerShapes.Shield) => "Hollow Aegis",
            (AuraAspects.Pure, TechniqueTypes.Forger, _, _) => "Spirit Lantern",

            (AuraAspects.Fire, TechniqueTypes.Striker, _, _) => "Dragon's Breath",
            (AuraAspects.Fire, TechniqueTypes.Enforcer, EnforcerTargets.Legs, _) => "Blazing Stride",
            (AuraAspects.Fire, TechniqueTypes.Enforcer, EnforcerTargets.Arms, _) => "Cinder Fang",
            (AuraAspects.Fire, TechniqueTypes.Enforcer, _, _) => "Burning Cloak",
            (AuraAspects.Fire, TechniqueTypes.Forger, _, ForgerShapes.Blade) => "Ember Lance",
            (AuraAspects.Fire, TechniqueTypes.Forger, _, ForgerShapes.Shield) => "Flame Bulwark",
            (AuraAspects.Fire, TechniqueTypes.Forger, _, _) => "Sunfire Orb",
            (AuraAspects.Fire, TechniqueTypes.Ruler, _, _) => "Void Dragon's Dance",

            (AuraAspects.Water, TechniqueTypes.Striker, _, _) => "Tidal Lance",
            (AuraAspects.Water, TechniqueTypes.Enforcer, EnforcerTargets.Legs, _) => "Flowing Current",
            (AuraAspects.Water, TechniqueTypes.Enforcer, EnforcerTargets.Arms, _) => "Riptide Strike",
            (AuraAspects.Water, TechniqueTypes.Enforcer, _, _) => "Mist Veil",
            (AuraAspects.Water, TechniqueTypes.Forger, _, ForgerShapes.Blade) => "Glacier Spear",
            (AuraAspects.Water, TechniqueTypes.Forger, _, ForgerShapes.Shield) => "Frost Mirror",
            (AuraAspects.Water, TechniqueTypes.Forger, _, _) => "Abyssal Pearl",
            (AuraAspects.Water, TechniqueTypes.Ruler, _, _) => "Maelstrom Surge",

            (AuraAspects.Wind, TechniqueTypes.Striker, _, _) => "Gale Cutter",
            (AuraAspects.Wind, TechniqueTypes.Enforcer, EnforcerTargets.Legs, _) => "Whisper Step",
            (AuraAspects.Wind, TechniqueTypes.Enforcer, EnforcerTargets.Arms, _) => "Zephyr Lash",
            (AuraAspects.Wind, TechniqueTypes.Enforcer, _, _) => "Storm Cloak",
            (AuraAspects.Wind, TechniqueTypes.Forger, _, ForgerShapes.Blade) => "Sky Razor",
            (AuraAspects.Wind, TechniqueTypes.Forger, _, ForgerShapes.Shield) => "Squall Barrier",
            (AuraAspects.Wind, TechniqueTypes.Forger, _, _) => "Cyclone Orb",
            (AuraAspects.Wind, TechniqueTypes.Ruler, _, _) => "Tempest Domain",

            (AuraAspects.Earth, TechniqueTypes.Striker, _, _) => "Stone Hammer",
            (AuraAspects.Earth, TechniqueTypes.Enforcer, EnforcerTargets.Legs, _) => "Tremor Stance",
            (AuraAspects.Earth, TechniqueTypes.Enforcer, EnforcerTargets.Arms, _) => "Granite Fist",
            (AuraAspects.Earth, TechniqueTypes.Enforcer, _, _) => "Titan's Shell",
            (AuraAspects.Earth, TechniqueTypes.Forger, _, ForgerShapes.Blade) => "Basalt Pike",
            (AuraAspects.Earth, TechniqueTypes.Forger, _, ForgerShapes.Shield) => "Obsidian Bulwark",
            (AuraAspects.Earth, TechniqueTypes.Forger, _, _) => "Monolith Core",
            (AuraAspects.Earth, TechniqueTypes.Ruler, _, _) => "Tectonic Quake",

            (AuraAspects.Life, TechniqueTypes.Striker, _, _) => "Vital Pulse",
            (AuraAspects.Life, TechniqueTypes.Enforcer, EnforcerTargets.Legs, _) => "Springbound Step",
            (AuraAspects.Life, TechniqueTypes.Enforcer, EnforcerTargets.Arms, _) => "Flourishing Palm",
            (AuraAspects.Life, TechniqueTypes.Enforcer, _, _) => "Verdant Surge",
            (AuraAspects.Life, TechniqueTypes.Forger, _, ForgerShapes.Blade) => "Thorn Spire",
            (AuraAspects.Life, TechniqueTypes.Forger, _, ForgerShapes.Shield) => "Briar Ward",
            (AuraAspects.Life, TechniqueTypes.Forger, _, _) => "Life Blossom",
            (AuraAspects.Life, TechniqueTypes.Ruler, _, _) => "Blooming Sanctuary",

            (AuraAspects.Sword, TechniqueTypes.Striker, _, _) => "Rippling Sword",
            (AuraAspects.Sword, TechniqueTypes.Enforcer, EnforcerTargets.Legs, _) => "Flash Step",
            (AuraAspects.Sword, TechniqueTypes.Enforcer, EnforcerTargets.Arms, _) => "Blade Dancer's Grip",
            (AuraAspects.Sword, TechniqueTypes.Enforcer, _, _) => "Flowing Edge",
            (AuraAspects.Sword, TechniqueTypes.Forger, _, ForgerShapes.Blade) => "Forged Spirit Blade",
            (AuraAspects.Sword, TechniqueTypes.Forger, _, ForgerShapes.Shield) => "Parry Ring",
            (AuraAspects.Sword, TechniqueTypes.Forger, _, _) => "Sword Star",
            (AuraAspects.Sword, TechniqueTypes.Ruler, _, _) => "Endless Sword",

            (AuraAspects.Force, TechniqueTypes.Striker, _, _) => "Kinetic Palm",
            (AuraAspects.Force, TechniqueTypes.Enforcer, EnforcerTargets.Legs, _) => "Momentum Stride",
            (AuraAspects.Force, TechniqueTypes.Enforcer, EnforcerTargets.Arms, _) => "Crushing Impact",
            (AuraAspects.Force, TechniqueTypes.Enforcer, _, _) => "Inertia Cloak",
            (AuraAspects.Force, TechniqueTypes.Forger, _, ForgerShapes.Blade) => "Vector Spear",
            (AuraAspects.Force, TechniqueTypes.Forger, _, ForgerShapes.Shield) => "Aegis Prism",
            (AuraAspects.Force, TechniqueTypes.Forger, _, ForgerShapes.Orb) => "Phantom Hands",
            (AuraAspects.Force, TechniqueTypes.Forger, _, _) => "Pulse Beacon",
            (AuraAspects.Force, TechniqueTypes.Ruler, _, _) => "Gravity Crush",

            _ => $"{aspect} {type}"
        };

    private static string BuildEffectSummary(string aspect, string type, string enforcerTarget, string forgerShape, bool requiresAura)
    {
        if (type == TechniqueTypes.Striker)
        {
            return string.Equals(aspect, AuraAspects.Life, StringComparison.OrdinalIgnoreCase)
                ? "Channels Life Madra: heals you (with risky overheal), withers living foes (slow + fragile), weak vs stone/wood."
                : $"Projects focused {aspect} Madra down the limb as a ranged strike.";
        }

        if (type == TechniqueTypes.Enforcer)
        {
            var spec = TechniqueEffectCatalog.ResolveEnforcer(aspect, enforcerTarget, power: 1f);
            if (enforcerTarget == EnforcerTargets.Legs)
            {
                return $"Enforces the legs with {aspect} Madra (+{spec.MoveSpeedBonus * 100f:0}% speed for {spec.DurationSeconds:0}s).";
            }

            if (enforcerTarget == EnforcerTargets.Arms)
            {
                return $"Enforces the arms with {aspect} Madra (+{spec.StrikePowerBonus * 100f:0}% strike power for {spec.DurationSeconds:0}s).";
            }

            var bits = new List<string>
            {
                $"+{spec.MoveSpeedBonus * 100f:0}% speed",
                $"-{spec.StrainReduction * 100f:0}% strain",
                $"{spec.DamageMitigation * 100f:0}% mitigation"
            };
            if (spec.CarryEncumbranceRelief > 0.01f)
            {
                bits.Add($"lighter carry ({spec.CarryEncumbranceRelief * 100f:0}%)");
            }

            if (spec.HealPerSecond > 0.01f)
            {
                bits.Add($"+{spec.HealPerSecond:0.#} HP/s (overheal risk)");
            }

            return $"Wraps the body in a {aspect} Cloak ({string.Join(", ", bits)} for {spec.DurationSeconds:0}s).";
        }

        if (type == TechniqueTypes.Forger)
        {
            if (TechniqueEffectCatalog.IsPhantomHandsForger(aspect, forgerShape))
            {
                return "Forges Phantom Hands: temporary pack-animal hauler that follows, then drops cargo when it fades.";
            }

            if (TechniqueEffectCatalog.CreatesCondensedStone(aspect, forgerShape))
            {
                return forgerShape == ForgerShapes.Shield
                    ? "Forges an Earth barrier and condenses surplus Madra into Condensed Stone."
                    : "Forges an Earth orb and condenses surplus Madra into Condensed Stone.";
            }

            return forgerShape switch
            {
                ForgerShapes.Blade => $"Forges a solid {aspect} Blade construct in the world (persists 16s).",
                ForgerShapes.Shield => $"Forges a protective {aspect} Barrier (mitigation while near it, 18s).",
                _ => $"Forges a lingering {aspect} Madra Orb construct in the world (persists 18s)."
            };
        }

        if (type == TechniqueTypes.Ruler)
        {
            if (string.Equals(aspect, AuraAspects.Life, StringComparison.OrdinalIgnoreCase))
            {
                return requiresAura
                    ? "Commands Life Vital Aura into a healing sanctuary (restores allies; no terrain crush)."
                    : "Life sanctuary domain.";
            }

            return requiresAura
                ? $"Commands ambient {aspect} Vital Aura into a massive AoE Ruler domain (fails without matching aura!)."
                : $"Ruler aura domain ({aspect}).";
        }

        return $"{aspect} technique";
    }

    private static TechniquePathAnalysis Invalid(string message) => new(
        IsValid: false,
        TechniqueType: TechniqueTypes.Striker,
        ResolvedAspect: AuraAspects.Pure,
        EnforcerTarget: EnforcerTargets.None,
        ForgerShape: ForgerShapes.None,
        SuggestedName: "Incomplete Path",
        EffectSummary: message,
        ResonanceFit: 0f,
        RequiredBpm: 50f,
        TargetPressureMin: 0.45f,
        TargetPressureMax: 0.72f,
        PreferredDirection: 1,
        RequiresAmbientAura: false,
        EstimatedMadraCost: 0f,
        EstimatedStrainCost: 0f,
        PowerMultiplier: 1f,
        ValidationMessage: message);
}
