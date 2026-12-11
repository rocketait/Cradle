using System.Text.Json;

namespace Game.Core.Models;

/// <summary>
/// Helpers for representing and manipulating a core's mixed affinity composition (normalized aspect weights summing to 1.0).
/// Serialized to compact JSON on <see cref="PlayerCore.AspectCompositionJson"/> (e.g. {"Fire":0.6,"Sword":0.4}).
/// </summary>
public static class CoreAspectMix
{
    public const float MinSignificantWeight = 0.00001f;
    public const float OppositeGuardWeight = 0.12f;

    /// <summary>
    /// Creates a 100% single-aspect JSON payload.
    /// </summary>
    public static string SingleAspectJson(string aspect)
    {
        var normalized = AuraAspects.Normalize(aspect);
        return Serialize(new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase) { [normalized] = 1f });
    }

    /// <summary>
    /// Parses and normalizes an aspect composition JSON string into aspect -> weight (summing to 1.0).
    /// </summary>
    public static Dictionary<string, float> Parse(string? json, string fallbackAspect = AuraAspects.Pure)
    {
        var result = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var raw = JsonSerializer.Deserialize<Dictionary<string, float>>(json);
                if (raw is not null)
                {
                    foreach (var (key, value) in raw)
                    {
                        if (float.IsFinite(value) && value > 0f && AuraAspects.IsValid(key))
                        {
                            var aspect = AuraAspects.Normalize(key);
                            result[aspect] = result.GetValueOrDefault(aspect) + value;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to single aspect below if legacy or malformed JSON is encountered.
            }
        }

        if (result.Count == 0)
        {
            result[AuraAspects.Normalize(fallbackAspect)] = 1f;
            return result;
        }

        NormalizeInPlace(result);
        return result;
    }

    /// <summary>
    /// Serializes a normalized aspect dictionary to deterministic compact JSON (sorted by weight descending).
    /// </summary>
    public static string Serialize(IDictionary<string, float> mix)
    {
        var clean = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in mix)
        {
            if (float.IsFinite(value) && value > 0f && AuraAspects.IsValid(key))
            {
                var aspect = AuraAspects.Normalize(key);
                clean[aspect] = clean.GetValueOrDefault(aspect) + value;
            }
        }

        if (clean.Count == 0)
        {
            clean[AuraAspects.Pure] = 1f;
        }
        else
        {
            NormalizeInPlace(clean);
        }

        var ordered = clean
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .ToDictionary(kv => kv.Key, kv => MathF.Round(kv.Value, 6));

        return JsonSerializer.Serialize(ordered);
    }

    /// <summary>
    /// Returns the effective dominant Path aspect of this core.
    /// Because Pure Madra acts like water, any non-Pure aspect present at &gt;= 15% defines the core's
    /// effective aspect (just watered down by the Pure share); otherwise returns Pure.
    /// </summary>
    public static string GetDominantAspect(IReadOnlyDictionary<string, float> mix)
    {
        string? bestElemental = null;
        float bestElementalWeight = -1f;

        foreach (var (aspect, weight) in mix)
        {
            if (string.Equals(aspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (weight > bestElementalWeight)
            {
                bestElementalWeight = weight;
                bestElemental = aspect;
            }
        }

        if (bestElemental is not null && bestElementalWeight >= 0.15f)
        {
            return bestElemental;
        }

        string best = AuraAspects.Pure;
        float bestWeight = -1f;
        foreach (var (aspect, weight) in mix)
        {
            if (weight > bestWeight)
            {
                bestWeight = weight;
                best = aspect;
            }
        }

        return best;
    }

    /// <summary>
    /// Computes elemental concentration/potency (0.55..1.0) for this core.
    /// A 100% Pure core has full 1.0 potency. When Pure Madra mixes into an aspected core,
    /// it acts like water—providing usable effective Madra while diluting potency proportional to the Pure share.
    /// </summary>
    public static float GetAspectPotency(IReadOnlyDictionary<string, float> mix)
    {
        var pureWeight = GetWeight(mix, AuraAspects.Pure);
        var hasElemental = mix.Any(kv =>
            !string.Equals(kv.Key, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase) &&
            kv.Value >= 0.02f);

        if (!hasElemental || pureWeight <= 0.01f)
        {
            return 1.0f;
        }

        return Math.Clamp(1.0f - pureWeight * 0.45f, 0.55f, 1.0f);
    }

    /// <summary>
    /// Formats a player-readable label such as "Pure" or "62% Fire / 38% Sword".
    /// </summary>
    public static string FormatSummary(IReadOnlyDictionary<string, float> mix)
    {
        var ordered = mix
            .Where(kv => kv.Value >= 0.03f)
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .ToList();

        if (ordered.Count == 0)
        {
            return AuraAspects.Pure;
        }

        if (ordered.Count == 1 || ordered[0].Value >= 0.97f)
        {
            return ordered[0].Key;
        }

        return string.Join(
            " / ",
            ordered.Take(3).Select(kv => $"{MathF.Round(kv.Value * 100f):F0}% {kv.Key}"));
    }

    /// <summary>
    /// True if any significant aspect currently in the core opposes <paramref name="incomingAspect"/>.
    /// </summary>
    public static bool HasOppositeTo(IReadOnlyDictionary<string, float> mix, string incomingAspect)
    {
        foreach (var (aspect, weight) in mix)
        {
            if (weight >= OppositeGuardWeight && AuraAspects.AreOpposites(aspect, incomingAspect))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the weight (0..1) of <paramref name="aspect"/> currently present in the core.
    /// </summary>
    public static float GetWeight(IReadOnlyDictionary<string, float> mix, string aspect) =>
        mix.TryGetValue(AuraAspects.Normalize(aspect), out var w) ? w : 0f;

    /// <summary>
    /// True if the core is effectively 100% Pure Madra.
    /// </summary>
    public static bool IsPure(IReadOnlyDictionary<string, float> mix) =>
        GetWeight(mix, AuraAspects.Pure) >= 0.98f;

    /// <summary>
    /// Computes the directional affinity-blend speed multiplier when cycling <paramref name="incomingAspect"/>
    /// into a core that has a configured <paramref name="targetMix"/>:
    /// - Moving TOWARD the target share (current &lt; target): easier (1.65x speed), smoothly approaching the goal.
    /// - Moving AWAY / overshooting the target share (current &gt;= target, or off-goal aspect): harder (0.30x speed),
    ///   protecting the chosen Path ratio while still allowing deliberate overrides.
    /// Returns 1.0 when no target ratio is configured.
    /// </summary>
    public static float GetTargetRatioSpeedMultiplier(
        IReadOnlyDictionary<string, float> currentMix,
        IReadOnlyDictionary<string, float>? targetMix,
        string incomingAspect)
    {
        if (targetMix is null || targetMix.Count == 0)
        {
            return 1.0f;
        }

        var normalized = AuraAspects.Normalize(incomingAspect);
        var targetWeight = GetWeight(targetMix, normalized);
        var currentWeight = GetWeight(currentMix, normalized);

        // Moving toward target ratio: easier!
        if (targetWeight > 0.01f && currentWeight < targetWeight - 0.01f)
        {
            return 1.65f;
        }

        // Already at/past target ratio, or off-goal aspect: harder to move away (still doable).
        return 0.30f;
    }

    /// <summary>
    /// Validates and normalizes a user-supplied target aspect ratio dictionary (rejecting opposite pairs).
    /// </summary>
    public static bool TryValidateTargetMix(
        IReadOnlyDictionary<string, float> rawMix,
        out string? normalizedJson,
        out string error)
    {
        normalizedJson = null;
        error = string.Empty;

        var clean = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in rawMix)
        {
            if (!float.IsFinite(value) || value <= 0f)
            {
                continue;
            }

            if (!AuraAspects.IsValid(key))
            {
                error = $"Unknown aspect '{key}'.";
                return false;
            }

            var norm = AuraAspects.Normalize(key);
            clean[norm] = clean.GetValueOrDefault(norm) + value;
        }

        if (clean.Count == 0)
        {
            error = "Target ratio must include at least one positive aspect weight.";
            return false;
        }

        if (clean.Count > 3)
        {
            error = "Target ratio supports up to 3 aspects per core.";
            return false;
        }

        var aspects = clean.Keys.ToList();
        for (var i = 0; i < aspects.Count; i++)
        {
            for (var j = i + 1; j < aspects.Count; j++)
            {
                if (AuraAspects.AreOpposites(aspects[i], aspects[j]))
                {
                    error = $"{aspects[i]} and {aspects[j]} are opposite aspects and cannot be combined in a core goal.";
                    return false;
                }
            }
        }

        normalizedJson = Serialize(clean);
        return true;
    }

    /// <summary>
    /// Gradually nudges <paramref name="mix"/> directly toward <paramref name="targetMix"/> (used by Refining Filter
    /// when a multi-aspect Path goal is configured).
    /// </summary>
    public static bool NudgeTowardTarget(
        Dictionary<string, float> mix,
        IReadOnlyDictionary<string, float> targetMix,
        float stepDelta)
    {
        if (stepDelta <= 0f || targetMix.Count == 0)
        {
            return false;
        }

        var changed = false;
        var allKeys = mix.Keys.Union(targetMix.Keys, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var key in allKeys)
        {
            var cur = mix.GetValueOrDefault(key);
            var target = targetMix.GetValueOrDefault(key);
            var diff = target - cur;
            if (MathF.Abs(diff) < 0.002f)
            {
                continue;
            }

            var move = Math.Clamp(diff, -stepDelta, stepDelta);
            mix[key] = MathF.Max(0f, cur + move);
            changed = true;
        }

        if (changed)
        {
            NormalizeInPlace(mix);
        }

        return changed;
    }

    /// <summary>
    /// Blends an incoming compatible aspect into the core mix.
    /// Pure Madra yields quickly to incoming aspects; aspected cores blend gradually into hybrids or full shifts.
    /// </summary>
    public static void BlendIn(Dictionary<string, float> mix, string incomingAspect, float blendDelta)
    {
        if (blendDelta <= 0f)
        {
            return;
        }

        var target = AuraAspects.Normalize(incomingAspect);
        var current = mix.GetValueOrDefault(target);
        if (current >= 0.992f)
        {
            mix.Clear();
            mix[target] = 1f;
            return;
        }

        // Pure is easiest to displace first when taking on an aspect.
        var clampedDelta = Math.Clamp(blendDelta, 0f, 1f - current);
        if (mix.TryGetValue(AuraAspects.Pure, out var pureWeight) &&
            !string.Equals(target, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase) &&
            pureWeight > 0f)
        {
            var takenFromPure = MathF.Min(pureWeight, clampedDelta);
            mix[AuraAspects.Pure] = pureWeight - takenFromPure;
            var remainingDelta = clampedDelta - takenFromPure;

            if (remainingDelta > 0f)
            {
                ReduceOtherAspects(mix, target, remainingDelta);
            }
        }
        else
        {
            ReduceOtherAspects(mix, target, clampedDelta);
        }

        mix[target] = current + clampedDelta;
        if (mix[target] >= 0.98f)
        {
            mix.Clear();
            mix[target] = 1f;
            return;
        }

        NormalizeInPlace(mix);
    }

    /// <summary>
    /// Purifies a mixed core toward <paramref name="targetAspect"/> by stripping away other aspects.
    /// Only works on aspects already present in the core (or Pure if none specified).
    /// </summary>
    public static bool PurifyToward(Dictionary<string, float> mix, string targetAspect, float purifyDelta)
    {
        if (purifyDelta <= 0f)
        {
            return false;
        }

        var target = AuraAspects.Normalize(targetAspect);
        var current = mix.GetValueOrDefault(target);
        if (current <= 0.01f || current >= 0.995f)
        {
            return false;
        }

        var gain = MathF.Min(1f - current, purifyDelta);
        ReduceOtherAspects(mix, target, gain);
        mix[target] = current + gain;
        NormalizeInPlace(mix);
        return true;
    }

    private static void ReduceOtherAspects(Dictionary<string, float> mix, string excludeAspect, float totalReduction)
    {
        float otherTotal = 0f;
        foreach (var (aspect, weight) in mix)
        {
            if (!string.Equals(aspect, excludeAspect, StringComparison.OrdinalIgnoreCase) && weight > 0f)
            {
                otherTotal += weight;
            }
        }

        if (otherTotal <= 0.0001f)
        {
            return;
        }

        var scale = MathF.Max(0f, (otherTotal - totalReduction) / otherTotal);
        foreach (var key in mix.Keys.ToList())
        {
            if (!string.Equals(key, excludeAspect, StringComparison.OrdinalIgnoreCase))
            {
                mix[key] *= scale;
            }
        }
    }

    private static void NormalizeInPlace(Dictionary<string, float> mix)
    {
        foreach (var key in mix.Keys.ToList())
        {
            if (mix[key] < MinSignificantWeight)
            {
                mix.Remove(key);
            }
        }

        if (mix.Count == 0)
        {
            mix[AuraAspects.Pure] = 1f;
            return;
        }

        var total = mix.Values.Sum();
        if (total <= 0.0001f)
        {
            mix.Clear();
            mix[AuraAspects.Pure] = 1f;
            return;
        }

        foreach (var key in mix.Keys.ToList())
        {
            mix[key] /= total;
        }
    }
}
