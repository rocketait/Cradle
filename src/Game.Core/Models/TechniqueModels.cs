using System.Text.Json;

namespace Game.Core.Models;

/// <summary>
/// The four foundational Sacred Arts technique classifications.
/// </summary>
public static class TechniqueTypes
{
    public const string Striker = "Striker";
    public const string Enforcer = "Enforcer";
    public const string Forger = "Forger";
    public const string Ruler = "Ruler";

    public static readonly IReadOnlyList<string> All = [Striker, Enforcer, Forger, Ruler];

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        All.Any(t => string.Equals(t, value.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? value) =>
        All.FirstOrDefault(t => string.Equals(t, value?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Striker;
}

/// <summary>
/// Anatomical region reinforced by an Enforcer technique.
/// </summary>
public static class EnforcerTargets
{
    public const string None = "None";
    public const string Legs = "Legs";
    public const string Arms = "Arms";
    public const string FullBody = "FullBody";
}

/// <summary>
/// Recognized external Madra construct shape traced by a Forger technique.
/// </summary>
public static class ForgerShapes
{
    public const string None = "None";
    public const string Blade = "Blade";
    public const string Shield = "Shield";
    public const string Orb = "Orb";
}

/// <summary>
/// Normalized Paper Doll body-space coordinate centered on the character's core (0, 0).
/// X: -1.2 (far left) to +1.2 (far right); Y: -1.2 (above head) to +1.2 (below feet).
/// </summary>
public readonly record struct PathPoint(float X, float Y);

/// <summary>
/// Deterministic per-character Madra channel signature derived from <see cref="PlayerCharacter.ResonanceSeed"/>.
/// Designed as a clean, extensible value object so future Iron Bodies, Remnants, and Elixirs can
/// layer additional personal channel offsets, cadence shifts, and resonance affinities without changing storage.
/// </summary>
public sealed record PersonalPathSignature(
    int Seed,
    float ArmBiasX,
    float ArmBiasY,
    float LegBiasX,
    float TorsoBiasY,
    float ExternalBiasX,
    float ExternalBiasY,
    int PreferredFlowDirection,
    float BpmOffset,
    float PressureBias)
{
    public static PersonalPathSignature FromCharacter(PlayerCharacter character) =>
        FromSeed(character.ResonanceSeed);

    public static PersonalPathSignature FromSeed(int seed)
    {
        unchecked
        {
            uint h = (uint)(seed == 0 ? 1337 : seed);
            h = (h ^ 2166136261u) * 16777619u;
            float NextSigned(ref uint state, float amplitude)
            {
                state = (state ^ (state >> 13)) * 1274126177u;
                var unit = (state & 0xFFFFu) / 65535f; // 0..1
                return MathF.Round((unit * 2f - 1f) * amplitude, 4);
            }

            var armX = NextSigned(ref h, 0.065f);
            var armY = NextSigned(ref h, 0.055f);
            var legX = NextSigned(ref h, 0.055f);
            var torsoY = NextSigned(ref h, 0.045f);
            var extX = NextSigned(ref h, 0.075f);
            var extY = NextSigned(ref h, 0.075f);
            var dir = (h & 1u) == 0u ? 1 : -1;
            var bpm = (Math.Abs(seed) % 5) - 2f;
            var pressBias = NextSigned(ref h, 0.035f);

            return new PersonalPathSignature(
                Seed: seed,
                ArmBiasX: armX,
                ArmBiasY: armY,
                LegBiasX: legX,
                TorsoBiasY: torsoY,
                ExternalBiasX: extX,
                ExternalBiasY: extY,
                PreferredFlowDirection: dir,
                BpmOffset: bpm,
                PressureBias: pressBias);
        }
    }

    /// <summary>
    /// Subtly warps a canonical starter blueprint into this character's unique personal Madra channel path.
    /// </summary>
    public IReadOnlyList<PathPoint> PersonalizePath(IReadOnlyList<PathPoint> canonical)
    {
        if (canonical.Count == 0)
        {
            return Array.Empty<PathPoint>();
        }

        var result = new List<PathPoint>(canonical.Count);
        for (var i = 0; i < canonical.Count; i++)
        {
            var pt = canonical[i];
            var dist = MathF.Sqrt(pt.X * pt.X + pt.Y * pt.Y);
            // Core anchor (near 0,0) stays centered; outer regions shift along this artist's personal channels.
            var weight = Math.Clamp((dist - 0.12f) / 0.55f, 0f, 1f);
            float dx = 0f;
            float dy = 0f;

            if (dist >= 0.78f)
            {
                dx = ExternalBiasX * weight;
                dy = ExternalBiasY * weight;
            }
            else if (MathF.Abs(pt.X) >= 0.30f && pt.Y < 0.35f)
            {
                dx = ArmBiasX * weight * MathF.Sign(pt.X);
                dy = ArmBiasY * weight;
            }
            else if (pt.Y >= 0.38f)
            {
                dx = LegBiasX * weight * (pt.X >= 0f ? 1f : -1f);
                dy = TorsoBiasY * weight;
            }
            else
            {
                dy = TorsoBiasY * weight;
            }

            result.Add(new PathPoint(
                MathF.Round(Math.Clamp(pt.X + dx, -1.15f, 1.15f), 3),
                MathF.Round(Math.Clamp(pt.Y + dy, -1.15f, 1.15f), 3)));
        }

        return result;
    }
}

/// <summary>
/// Analysis result of a player-drawn Paper Doll path before and during weaving.
/// </summary>
public sealed record TechniquePathAnalysis(
    bool IsValid,
    string TechniqueType,
    string ResolvedAspect,
    string EnforcerTarget,
    string ForgerShape,
    string SuggestedName,
    string EffectSummary,
    float ResonanceFit,
    float RequiredBpm,
    float TargetPressureMin,
    float TargetPressureMax,
    int PreferredDirection,
    bool RequiresAmbientAura,
    float EstimatedMadraCost,
    float EstimatedStrainCost,
    float PowerMultiplier,
    string? ValidationMessage = null);

/// <summary>
/// Starter blueprint entry in <see cref="TechniqueCatalog"/> showing a canonical Paper Doll path for an aspect.
/// </summary>
public sealed record TechniqueBlueprint(
    string Id,
    string Name,
    string Aspect,
    string TechniqueType,
    string EnforcerTarget,
    string ForgerShape,
    string Description,
    IReadOnlyList<PathPoint> CanonicalPoints);

/// <summary>
/// Persistent custom or learned Sacred Arts technique bound to a character's spirit (stored in SQL).
/// </summary>
public sealed class PlayerTechnique
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid CharacterId { get; set; }

    /// <summary>
    /// The specific <see cref="PlayerCore.Id"/> this technique is bound to.
    /// Switching split cores automatically swaps the player's available bound techniques!
    /// </summary>
    public Guid CoreId { get; set; }

    public int SlotIndex { get; set; }

    public string Name { get; set; } = "Unnamed Technique";

    public string TechniqueType { get; set; } = TechniqueTypes.Striker;

    public string Aspect { get; set; } = AuraAspects.Pure;

    public string EnforcerTarget { get; set; } = EnforcerTargets.None;

    public string ForgerShape { get; set; } = ForgerShapes.None;

    /// <summary>
    /// Serialized JSON array of normalized Paper Doll <see cref="PathPoint"/> coordinates drawn by the player.
    /// </summary>
    public string PathPointsJson { get; set; } = "[]";

    /// <summary>
    /// How well the drawn path &amp; weave aligned with this character's <see cref="PersonalPathSignature"/> (0..100).
    /// </summary>
    public float ResonanceScore { get; set; } = 75f;

    /// <summary>
    /// Spirit binding mastery (0..100), growing each time the player practices or casts this technique.
    /// Higher mastery improves power and lowers Madra/Strain cost.
    /// </summary>
    public float BindingMastery { get; set; } = 10f;

    public float MadraCost { get; set; } = 16f;

    public float StrainCost { get; set; } = 10f;

    public float PowerMultiplier { get; set; } = 1.0f;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public const int MaxSerializedPathPoints = 128;

    public static string SerializePath(IReadOnlyList<PathPoint> points)
    {
        var compact = ResampleUniformByArcLength(points, MaxSerializedPathPoints)
            .Select(p => new PathPoint(MathF.Round(p.X, 3), MathF.Round(p.Y, 3)))
            .ToArray();
        return JsonSerializer.Serialize(compact);
    }

    /// <summary>
    /// Uniformly resamples a polyline along its arc length so long hand-drawn strokes (such as Ruler sigils)
    /// are smoothly downsampled from start to finish rather than truncated at a fixed point count.
    /// </summary>
    public static List<PathPoint> ResampleUniformByArcLength(IReadOnlyList<PathPoint> raw, int maxPoints)
    {
        var cleaned = new List<PathPoint>();
        foreach (var pt in raw)
        {
            if (!float.IsFinite(pt.X) || !float.IsFinite(pt.Y))
            {
                continue;
            }

            var clamped = new PathPoint(Math.Clamp(pt.X, -1.2f, 1.2f), Math.Clamp(pt.Y, -1.2f, 1.2f));
            if (cleaned.Count == 0)
            {
                cleaned.Add(clamped);
            }
            else
            {
                var prev = cleaned[^1];
                var dx = clamped.X - prev.X;
                var dy = clamped.Y - prev.Y;
                if (dx * dx + dy * dy >= 0.0004f) // >= 0.02 spacing
                {
                    cleaned.Add(clamped);
                }
            }
        }

        if (cleaned.Count <= maxPoints || maxPoints < 2)
        {
            return cleaned;
        }

        // Compute cumulative arc length along the cleaned stroke.
        var cumLen = new float[cleaned.Count];
        float totalLen = 0f;
        for (var i = 1; i < cleaned.Count; i++)
        {
            var dx = cleaned[i].X - cleaned[i - 1].X;
            var dy = cleaned[i].Y - cleaned[i - 1].Y;
            totalLen += MathF.Sqrt(dx * dx + dy * dy);
            cumLen[i] = totalLen;
        }

        if (totalLen <= 0.0001f)
        {
            return cleaned.Take(maxPoints).ToList();
        }

        var resampled = new List<PathPoint>(maxPoints) { cleaned[0] };
        int seg = 1;
        for (var i = 1; i < maxPoints - 1; i++)
        {
            var targetDist = (i / (float)(maxPoints - 1)) * totalLen;
            while (seg < cleaned.Count - 1 && cumLen[seg] < targetDist)
            {
                seg++;
            }

            var prevDist = cumLen[seg - 1];
            var segLen = MathF.Max(0.00001f, cumLen[seg] - prevDist);
            var t = Math.Clamp((targetDist - prevDist) / segLen, 0f, 1f);
            var a = cleaned[seg - 1];
            var b = cleaned[seg];
            resampled.Add(new PathPoint(
                a.X + (b.X - a.X) * t,
                a.Y + (b.Y - a.Y) * t));
        }

        resampled.Add(cleaned[^1]);
        return resampled;
    }

    public static IReadOnlyList<PathPoint> DeserializePath(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<PathPoint>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<PathPoint>>(json) ?? (IReadOnlyList<PathPoint>)Array.Empty<PathPoint>();
        }
        catch
        {
            return Array.Empty<PathPoint>();
        }
    }

    public PlayerTechnique Clone() => new()
    {
        Id = Id,
        CharacterId = CharacterId,
        CoreId = CoreId,
        SlotIndex = SlotIndex,
        Name = Name,
        TechniqueType = TechniqueType,
        Aspect = Aspect,
        EnforcerTarget = EnforcerTarget,
        ForgerShape = ForgerShape,
        PathPointsJson = PathPointsJson,
        ResonanceScore = ResonanceScore,
        BindingMastery = BindingMastery,
        MadraCost = MadraCost,
        StrainCost = StrainCost,
        PowerMultiplier = PowerMultiplier,
        CreatedAt = CreatedAt
    };
}
