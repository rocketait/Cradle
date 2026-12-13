namespace Game.Core.Models;

/// <summary>
/// Curated starter Sacred Arts technique blueprints across aspects and technique classes,
/// including Sacred Valley clan/school signature Paths.
/// Each blueprint stores a canonical Paper Doll path that is automatically personalized per character
/// via <see cref="PersonalPathSignature.PersonalizePath"/> so every player's ideal path is unique.
/// </summary>
public static class TechniqueCatalog
{
    // --- Distinct Canonical Paper Doll Path Templates (normalized coordinates centered on core 0,0) ---

    // STRIKERS (8 distinct on-body limb/channel trajectories — unmistakable even in dual-element cores!)

    // Pure Striker (Empty Palm): Clean straight channel out the right shoulder & right palm
    private static readonly PathPoint[] PureStrikerPath =
    [
        new(0.00f, 0.00f), new(0.14f, -0.22f), new(0.34f, -0.46f),
        new(0.48f, -0.32f), new(0.60f, -0.10f), new(0.72f, 0.14f)
    ];

    // Fire Striker (Dragon's Breath): Vertical surge straight up the spine/chest out the mouth & crown
    private static readonly PathPoint[] FireStrikerPath =
    [
        new(0.00f, 0.08f), new(0.00f, -0.14f), new(0.00f, -0.38f),
        new(0.00f, -0.62f), new(0.00f, -0.86f), new(0.00f, -1.08f)
    ];

    // Water Striker (Tidal Lance): Flowing wave channel out the left arm & palm
    private static readonly PathPoint[] WaterStrikerPath =
    [
        new(0.00f, 0.00f), new(-0.16f, -0.18f), new(-0.34f, -0.46f),
        new(-0.48f, -0.30f), new(-0.62f, -0.06f), new(-0.74f, 0.16f)
    ];

    // Wind Striker (Gale Cutter): Diagonal cross-body slash from left shoulder across core out right palm
    private static readonly PathPoint[] WindStrikerPath =
    [
        new(-0.34f, -0.48f), new(-0.16f, -0.26f), new(0.02f, -0.02f),
        new(0.24f, -0.30f), new(0.44f, -0.24f), new(0.60f, -0.02f), new(0.74f, 0.16f)
    ];

    // Earth Striker (Stone Hammer): Grounded downward surge straight down the right leg into the earth
    private static readonly PathPoint[] EarthStrikerPath =
    [
        new(0.00f, 0.00f), new(0.12f, 0.22f), new(0.22f, 0.46f),
        new(0.24f, 0.72f), new(0.24f, 0.94f), new(0.24f, 1.12f)
    ];

    // Life Striker (Vital Pulse): Rising heart-to-high-left-arm arc
    private static readonly PathPoint[] LifeStrikerPath =
    [
        new(0.00f, 0.10f), new(0.00f, -0.24f), new(-0.16f, -0.50f),
        new(-0.38f, -0.54f), new(-0.54f, -0.34f), new(-0.64f, -0.10f)
    ];

    // Sword Striker (Rippling Sword): Drawing blade-slash from left hip diagonally up through core & out right arm
    private static readonly PathPoint[] SwordStrikerPath =
    [
        new(-0.22f, 0.34f), new(-0.08f, 0.12f), new(0.08f, -0.12f),
        new(0.28f, -0.40f), new(0.48f, -0.36f), new(0.62f, -0.12f), new(0.74f, 0.14f)
    ];

    // Force Striker (Kinetic Palm): Broad twin-arm shockwave arching smoothly from left palm across shoulders to right palm
    private static readonly PathPoint[] ForceStrikerPath =
    [
        new(-0.70f, 0.12f), new(-0.50f, -0.18f), new(-0.26f, -0.34f),
        new(0.00f, -0.32f), new(0.26f, -0.34f), new(0.50f, -0.18f), new(0.70f, 0.12f)
    ];

    // ENFORCERS (8 distinct looping body circuits across Legs / Arms / FullBody)

    // Pure Enforcer (Soul Cloak - FullBody): Balanced inner torso circuit
    private static readonly PathPoint[] PureEnforcerPath =
    [
        new(0.00f, 0.00f), new(0.24f, -0.18f), new(0.26f, -0.48f), new(0.00f, -0.58f),
        new(-0.26f, -0.48f), new(-0.26f, 0.06f), new(-0.22f, 0.36f), new(0.00f, 0.40f),
        new(0.24f, 0.32f), new(0.26f, -0.08f), new(0.06f, -0.34f), new(-0.16f, -0.10f), new(0.00f, 0.05f)
    ];

    // Fire Enforcer (Burning Cloak - Legs): Aggressive tight double-coil starting down right leg
    private static readonly PathPoint[] FireEnforcerPath =
    [
        new(0.00f, 0.08f), new(0.18f, 0.44f), new(0.28f, 0.76f), new(0.24f, 1.04f),
        new(0.10f, 0.92f), new(0.12f, 0.56f), new(-0.12f, 0.56f), new(-0.28f, 0.76f),
        new(-0.24f, 1.02f), new(-0.10f, 0.94f), new(-0.16f, 0.48f), new(0.00f, 0.24f)
    ];

    // Water Enforcer (Flowing Current - Legs): Smooth figure-8 glide weaving both legs
    private static readonly PathPoint[] WaterEnforcerPath =
    [
        new(0.00f, 0.08f), new(-0.18f, 0.44f), new(-0.28f, 0.74f), new(-0.24f, 1.02f),
        new(-0.10f, 0.94f), new(-0.12f, 0.56f), new(0.12f, 0.56f), new(0.28f, 0.76f),
        new(0.24f, 1.04f), new(0.10f, 0.92f), new(0.16f, 0.48f), new(0.00f, 0.24f)
    ];

    // Wind Enforcer (Whisper Step - Legs): Tight ascending whirl around left leg & hip
    private static readonly PathPoint[] WindEnforcerPath =
    [
        new(0.00f, 0.12f), new(-0.16f, 0.48f), new(-0.30f, 0.68f), new(-0.14f, 0.82f),
        new(-0.30f, 0.96f), new(-0.16f, 1.10f), new(-0.08f, 0.90f), new(-0.24f, 0.72f),
        new(-0.10f, 0.54f), new(0.16f, 0.64f), new(0.22f, 0.92f), new(0.08f, 0.52f)
    ];

    // Earth Enforcer (Titan's Shell - FullBody): Broad square armor frame sealing torso & shoulders
    private static readonly PathPoint[] EarthEnforcerPath =
    [
        new(0.00f, 0.00f), new(0.30f, 0.00f), new(0.30f, -0.56f), new(0.00f, -0.60f),
        new(-0.30f, -0.56f), new(-0.30f, 0.36f), new(0.00f, 0.38f), new(0.30f, 0.36f),
        new(0.30f, -0.24f), new(-0.24f, -0.24f), new(-0.24f, 0.18f), new(0.22f, 0.18f)
    ];

    // Life Enforcer (Verdant Surge - FullBody): Crown-to-core concentric renewal loop through torso & head
    private static readonly PathPoint[] LifeEnforcerPath =
    [
        new(0.00f, 0.04f), new(-0.20f, -0.20f), new(-0.20f, -0.56f), new(-0.14f, -0.94f),
        new(0.00f, -1.10f), new(0.14f, -0.94f), new(0.20f, -0.56f), new(0.22f, 0.16f),
        new(0.00f, 0.34f), new(-0.22f, 0.16f), new(-0.12f, -0.34f), new(0.12f, -0.34f), new(0.00f, 0.00f)
    ];

    // Sword Enforcer (Blade Dancer's Grip - Arms): Rapid tight spiral coils around right arm
    private static readonly PathPoint[] SwordEnforcerPath =
    [
        new(0.00f, 0.00f), new(0.28f, -0.40f), new(0.46f, -0.42f), new(0.58f, -0.18f),
        new(0.68f, 0.08f), new(0.54f, 0.12f), new(0.42f, -0.14f), new(0.52f, -0.34f),
        new(0.64f, -0.06f), new(0.46f, -0.22f), new(0.32f, -0.40f)
    ];

    // Force Enforcer (Crushing Impact - Arms): Heavy kinetic spiral coils around left arm
    private static readonly PathPoint[] ForceEnforcerPath =
    [
        new(0.00f, 0.00f), new(-0.28f, -0.40f), new(-0.46f, -0.42f), new(-0.58f, -0.18f),
        new(-0.68f, 0.08f), new(-0.54f, 0.12f), new(-0.42f, -0.14f), new(-0.52f, -0.34f),
        new(-0.64f, -0.06f), new(-0.46f, -0.22f), new(-0.32f, -0.40f)
    ];

    // FORGERS (8 distinct off-body sculpted shapes across Blade / Shield / Orb)

    // Pure Forger (Hollow Aegis - Shield): Off-body left-side wide clear shield ring
    private static readonly PathPoint[] PureForgerPath =
    [
        new(0.00f, 0.00f), new(-0.36f, -0.42f), new(-0.56f, -0.34f),
        new(-0.84f, -0.52f), new(-1.10f, -0.22f), new(-1.10f, 0.18f),
        new(-0.88f, 0.42f), new(-0.56f, 0.30f), new(-0.54f, -0.10f), new(-0.82f, -0.48f)
    ];

    // Fire Forger (Ember Lance - Blade): Off-body upper-right jagged flame spear
    private static readonly PathPoint[] FireForgerPath =
    [
        new(0.00f, 0.00f), new(0.36f, -0.38f), new(0.64f, 0.02f),
        new(0.84f, -0.12f), new(0.96f, -0.42f), new(1.06f, -0.78f),
        new(0.98f, -0.84f), new(0.86f, -0.46f), new(0.78f, -0.16f)
    ];

    // Water Forger (Frost Mirror - Shield): Off-body right-side wide reflective mirror shield
    private static readonly PathPoint[] WaterForgerPath =
    [
        new(0.00f, 0.00f), new(0.36f, -0.42f), new(0.56f, -0.34f),
        new(0.84f, -0.52f), new(1.10f, -0.22f), new(1.10f, 0.18f),
        new(0.88f, 0.42f), new(0.56f, 0.30f), new(0.54f, -0.10f), new(0.82f, -0.48f)
    ];

    // Wind Forger (Cyclone Orb - Orb): Off-body upper-left tight swirling vortex sphere
    private static readonly PathPoint[] WindForgerPath =
    [
        new(0.00f, 0.00f), new(-0.36f, -0.42f), new(-0.74f, -0.30f),
        new(-0.92f, -0.42f), new(-1.08f, -0.28f), new(-1.04f, -0.08f),
        new(-0.86f, -0.06f), new(-0.76f, -0.24f), new(-0.90f, -0.40f)
    ];

    // Earth Forger (Obsidian Bulwark - Shield): Off-body lower-right heavy monolith barrier
    private static readonly PathPoint[] EarthForgerPath =
    [
        new(0.00f, 0.00f), new(0.34f, 0.12f), new(0.54f, 0.24f),
        new(0.54f, -0.04f), new(1.06f, -0.04f), new(1.10f, 0.34f),
        new(1.06f, 0.68f), new(0.54f, 0.68f), new(0.52f, 0.28f), new(0.56f, -0.02f)
    ];

    // Life Forger (Life Blossom - Orb): Off-body lower-left compact glowing orb
    private static readonly PathPoint[] LifeForgerPath =
    [
        new(0.00f, 0.00f), new(-0.36f, -0.38f), new(-0.74f, 0.06f),
        new(-0.92f, -0.06f), new(-1.08f, 0.08f), new(-1.04f, 0.28f),
        new(-0.86f, 0.30f), new(-0.76f, 0.12f), new(-0.90f, -0.04f)
    ];

    // Sword Forger (Forged Spirit Blade - Blade): Off-body upper-left sleek vertical spirit sword
    private static readonly PathPoint[] SwordForgerPath =
    [
        new(0.00f, 0.00f), new(-0.36f, -0.38f), new(-0.72f, 0.04f),
        new(-0.92f, 0.10f), new(-0.94f, -0.26f), new(-0.94f, -0.78f),
        new(-0.86f, -0.84f), new(-0.84f, -0.30f), new(-0.86f, 0.08f)
    ];

    // Force Forger (Aegis Prism - Shield): Off-body upper-right crisp diamond force prism
    private static readonly PathPoint[] ForceForgerPath =
    [
        new(0.00f, 0.00f), new(0.28f, -0.46f), new(0.46f, -0.68f),
        new(0.78f, -1.02f), new(1.10f, -0.68f), new(0.78f, -0.32f),
        new(0.46f, -0.66f), new(0.78f, -1.00f)
    ];

    // Force Forger Orb (Phantom Hands): Reuse proven Life Blossom Orb geometry (classifier-stable)
    private static readonly PathPoint[] ForcePhantomHandsPath = LifeForgerPath;

    // RULERS (7 distinct intricate outer aura sigils — comfortable ~6.5-9.0 units to trace smoothly in one drag!)
    private static readonly PathPoint[] FireRulerPath = BuildStarRulerSigil(lobes: 5, loops: 1.15f, baseR: 0.90f, amp: 0.16f, startAngle: -MathF.PI / 2f, cw: true);
    private static readonly PathPoint[] WaterRulerPath = BuildSpiralRulerSigil();
    private static readonly PathPoint[] WindRulerPath = BuildTwinCycloneRulerSigil();
    private static readonly PathPoint[] EarthRulerPath = BuildHexQuakeRulerSigil();
    private static readonly PathPoint[] LifeRulerPath = BuildStarRulerSigil(lobes: 4, loops: 1.15f, baseR: 0.88f, amp: 0.19f, startAngle: -MathF.PI / 4f, cw: false);
    private static readonly PathPoint[] SwordRulerPath = BuildStarRulerSigil(lobes: 6, loops: 1.12f, baseR: 0.91f, amp: 0.16f, startAngle: -MathF.PI / 2f, cw: true);
    private static readonly PathPoint[] ForceRulerPath = BuildStarRulerSigil(lobes: 3, loops: 1.25f, baseR: 0.90f, amp: 0.18f, startAngle: MathF.PI / 2f, cw: false);

    private static PathPoint[] BuildStarRulerSigil(int lobes, float loops, float baseR, float amp, float startAngle, bool cw)
    {
        var dir = cw ? 1f : -1f;
        var entryX = MathF.Cos(startAngle) * (baseR + amp);
        var entryY = MathF.Sin(startAngle) * (baseR + amp);
        var pts = new List<PathPoint>
        {
            new(0f, 0f),
            new(MathF.Round(entryX * 0.52f, 3), MathF.Round(entryY * 0.52f, 3))
        };
        const int steps = 36;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var angle = startAngle + dir * t * MathF.Tau * loops;
            var r = baseR + amp * MathF.Cos(t * MathF.Tau * lobes * loops);
            pts.Add(new PathPoint(
                MathF.Round(MathF.Cos(angle) * r, 3),
                MathF.Round(MathF.Sin(angle) * r, 3)));
        }
        return pts.ToArray();
    }

    private static PathPoint[] BuildSpiralRulerSigil()
    {
        var pts = new List<PathPoint> { new(0f, 0f), new(0.55f, -0.50f) };
        const int steps = 34;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var angle = -MathF.PI / 4f + t * MathF.Tau * 1.48f;
            var r = 1.08f - 0.30f * t;
            pts.Add(new PathPoint(
                MathF.Round(MathF.Cos(angle) * r, 3),
                MathF.Round(MathF.Sin(angle) * r, 3)));
        }
        return pts.ToArray();
    }

    private static PathPoint[] BuildTwinCycloneRulerSigil()
    {
        // Sweeping outer lemniscate / twin-vortex figure-8 spanning left and right ambient aura
        var pts = new List<PathPoint> { new(0f, 0f), new(0.60f, -0.46f) };
        const int steps = 34;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var theta = -MathF.PI / 2f + t * MathF.Tau * 1.10f;
            var x = 1.06f * MathF.Cos(theta);
            var y = 0.86f * MathF.Sin(2f * theta);
            // Push slightly outward near the top/bottom so the twin loops sweep wide through outer space
            if (MathF.Abs(x) < 0.38f)
            {
                y = y >= 0f ? MathF.Max(y, 0.72f) : MathF.Min(y, -0.72f);
            }
            pts.Add(new PathPoint(MathF.Round(x, 3), MathF.Round(y, 3)));
        }
        return pts.ToArray();
    }

    private static PathPoint[] BuildHexQuakeRulerSigil()
    {
        // Sharp stepped hexagonal seismic ring with jagged corner notches spanning outer ambient aura
        var pts = new List<PathPoint> { new(0f, 0f), new(0f, 0.58f), new(0f, 1.10f) };
        const int sides = 6;
        for (var i = 0; i <= sides + 1; i++)
        {
            var a1 = MathF.PI / 2f + (i / (float)sides) * MathF.Tau;
            var aMid = MathF.PI / 2f + ((i + 0.5f) / sides) * MathF.Tau;
            pts.Add(new PathPoint(MathF.Round(MathF.Cos(a1) * 1.12f, 3), MathF.Round(MathF.Sin(a1) * 1.12f, 3)));
            if (i <= sides)
            {
                pts.Add(new PathPoint(MathF.Round(MathF.Cos(aMid) * 0.88f, 3), MathF.Round(MathF.Sin(aMid) * 0.88f, 3)));
            }
        }
        return pts.ToArray();
    }

    public static IReadOnlyList<TechniqueBlueprint> All { get; } =
    [
        // --- PURE (No Ruler since Pure Vital Aura does not exist in the world) ---
        new("pure-empty-palm", "Empty Palm", AuraAspects.Pure, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Channel Pure Madra straight down your right arm to strike through an opponent's core.", PureStrikerPath),
        new("pure-soul-cloak", "Soul Cloak", AuraAspects.Pure, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Loop Pure Madra around your torso for smooth speed and reduced Channel Strain.", PureEnforcerPath),
        new("pure-hollow-aegis", "Hollow Aegis", AuraAspects.Pure, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Extend Pure Madra off your left side to forge a clear, resilient defensive barrier.", PureForgerPath),

        // --- FIRE ---
        new("fire-dragons-breath", "Dragon's Breath", AuraAspects.Fire, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Drive scorching Fire Madra straight up your spine and out your mouth in a searing beam.", FireStrikerPath),
        new("fire-burning-cloak", "Burning Cloak", AuraAspects.Fire, TechniqueTypes.Enforcer, EnforcerTargets.Legs, ForgerShapes.None,
            "Coil explosive Fire Madra down your right leg first, then across both legs for blazing bursts.", FireEnforcerPath),
        new("fire-ember-lance", "Ember Lance", AuraAspects.Fire, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Blade,
            "Shape condensed Fire Madra off your upper-right hand into a jagged spear of solid flame.", FireForgerPath),
        new("fire-void-dragons-dance", "Void Dragon's Dance", AuraAspects.Fire, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "5-point flame star sigil that ignites surrounding Fire Vital Aura into a massive storm (requires Fire aura!).", FireRulerPath),

        // --- WATER ---
        new("water-tidal-lance", "Tidal Lance", AuraAspects.Water, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Pressurize Water Madra in a sweeping wave down your left arm into a high-velocity torrent.", WaterStrikerPath),
        new("water-flowing-current", "Flowing Current", AuraAspects.Water, TechniqueTypes.Enforcer, EnforcerTargets.Legs, ForgerShapes.None,
            "Wrap your legs in a smooth left-to-right figure-8 Water loop to glide rapidly.", WaterEnforcerPath),
        new("water-frost-mirror", "Frost Mirror", AuraAspects.Water, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Forge a gleaming reflective Water shield off your right side.", WaterForgerPath),
        new("water-maelstrom-surge", "Maelstrom Surge", AuraAspects.Water, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Inward-contracting spiral sigil that turns local Water Vital Aura into a whirlpool domain (requires Water aura!).", WaterRulerPath),

        // --- WIND ---
        new("wind-gale-cutter", "Gale Cutter", AuraAspects.Wind, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Whip Wind Madra diagonally from your left shoulder across your chest and out your right palm.", WindStrikerPath),
        new("wind-whisper-step", "Whisper Step", AuraAspects.Wind, TechniqueTypes.Enforcer, EnforcerTargets.Legs, ForgerShapes.None,
            "Spin tight rising Wind coils around your left leg and hips for effortless speed.", WindEnforcerPath),
        new("wind-cyclone-orb", "Cyclone Orb", AuraAspects.Wind, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Compress Wind Madra off your upper-left shoulder into a hovering vortex sphere.", WindForgerPath),
        new("wind-tempest-domain", "Tempest Domain", AuraAspects.Wind, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Sweeping twin-cyclone figure-8 sigil that turns local Wind Vital Aura into a howling vortex (requires Wind aura!).", WindRulerPath),

        // --- EARTH ---
        new("earth-stone-hammer", "Stone Hammer", AuraAspects.Earth, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Drive dense Earth Madra straight down your right leg to unleash a heavy seismic shockwave.", EarthStrikerPath),
        new("earth-titans-shell", "Titan's Shell", AuraAspects.Earth, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Anchor Earth Madra in a heavy squared torso frame to harden your channels against strain.", EarthEnforcerPath),
        new("earth-obsidian-bulwark", "Obsidian Bulwark", AuraAspects.Earth, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Forge a heavy rectangular stone monolith wall and condense leftover Earth Madra into Condensed Stone.", EarthForgerPath),
        new("earth-tectonic-quake", "Tectonic Quake", AuraAspects.Earth, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Jagged hexagonal seismic sigil commanding ambient Earth Vital Aura to shatter the ground (requires Earth aura!).", EarthRulerPath),

        // --- LIFE ---
        new("life-vital-pulse", "Vital Pulse", AuraAspects.Life, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Arc Life Madra to knit your own wounds (overheal risks fragility) and wither a living foe's lifeline.", LifeStrikerPath),
        new("life-verdant-surge", "Verdant Surge", AuraAspects.Life, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Circulate restorative Life loops for steady healing — excess vitality overflows and leaves you briefly vulnerable.", LifeEnforcerPath),
        new("life-blossom", "Life Blossom", AuraAspects.Life, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Forge a radiant Life Orb off your lower-left hand that pulses gently in the world.", LifeForgerPath),
        new("life-blooming-sanctuary", "Blooming Sanctuary", AuraAspects.Life, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "4-petal lotus sigil turning Life Vital Aura into a healing sanctuary (requires Life aura!).", LifeRulerPath),

        // --- SWORD ---
        new("sword-rippling-sword", "Rippling Sword", AuraAspects.Sword, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Draw razor Sword Madra diagonally from your left hip through your core and slash out your right arm.", SwordStrikerPath),
        new("sword-blade-dancers-grip", "Blade Dancer's Grip", AuraAspects.Sword, TechniqueTypes.Enforcer, EnforcerTargets.Arms, ForgerShapes.None,
            "Coil keen Sword Madra tightly around your right arm to amplify strikes and slash speed.", SwordEnforcerPath),
        new("sword-spirit-blade", "Forged Spirit Blade", AuraAspects.Sword, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Blade,
            "Extend Sword Madra off your upper-left side to forge a tall vertical spirit blade.", SwordForgerPath),
        new("sword-endless-sword", "Endless Sword", AuraAspects.Sword, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "6-point crossed-blade star sigil resonating with ambient Sword Vital Aura (requires Sword aura!).", SwordRulerPath),

        // --- FORCE ---
        new("force-kinetic-palm", "Kinetic Palm", AuraAspects.Force, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Channel concentrated Force Madra across both arms from left palm through core to right palm.", ForceStrikerPath),
        new("force-crushing-impact", "Crushing Impact", AuraAspects.Force, TechniqueTypes.Enforcer, EnforcerTargets.Arms, ForgerShapes.None,
            "Coil heavy kinetic Force loops around your left arm for devastating strikes.", ForceEnforcerPath),
        new("force-aegis-prism", "Aegis Prism", AuraAspects.Force, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Forge a crisp violet diamond Force prism above your right shoulder.", ForceForgerPath),
        new("force-phantom-hands", "Phantom Hands", AuraAspects.Force, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Shape Force Madra into ghostly pack-hands that follow you like a mule for a few minutes, then drop what they carry.", ForcePhantomHandsPath),
        new("force-gravity-crush", "Gravity Crush", AuraAspects.Force, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "3-lobe pinched gravity halo commanding surrounding Force Vital Aura to crush downward (requires Force aura!).", ForceRulerPath),

        // --- LIGHT (Wei / Heaven's Glory / Holy Wind) ---
        new("light-foxfire-lance", "Foxfire Lance", AuraAspects.Light, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Drive brilliant Light Madra up the spine and out as a searing white beam.", FireStrikerPath),
        new("light-solar-cloak", "Solar Cloak", AuraAspects.Light, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Wrap the torso in radiant Light loops that dazzle and steady the channels.", PureEnforcerPath),
        new("light-prism-aegis", "Prism Aegis", AuraAspects.Light, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Forge a refracting pane of Light Madra off your left side.", PureForgerPath),
        new("light-dawn-corona", "Dawn Corona", AuraAspects.Light, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Radiant star sigil that commands ambient Light Vital Aura (requires Light aura!).", FireRulerPath),

        // --- DREAMS (Wei / Holy Wind) ---
        new("dreams-mirage-pulse", "Mirage Pulse", AuraAspects.Dreams, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Pulse Dreams Madra across both palms to scramble an enemy's senses.", ForceStrikerPath),
        new("dreams-whisper-step", "Dreamstep", AuraAspects.Dreams, TechniqueTypes.Enforcer, EnforcerTargets.Legs, ForgerShapes.None,
            "Coil illusory Dreams Madra around the legs so footfalls seem to come from elsewhere.", WindEnforcerPath),
        new("dreams-fox-veil", "Fox Veil", AuraAspects.Dreams, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Forge a hovering orb of Dreams Madra that bends light and sound nearby.", WindForgerPath),
        new("dreams-sleeping-mire", "Sleeping Mire", AuraAspects.Dreams, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Twin-vortex sigil that thickens ambient Dreams Vital Aura into a disorienting haze (requires Dreams aura!).", WindRulerPath),

        // --- VENOM (Li Clan) ---
        new("venom-serpents-fang", "Serpent's Fang", AuraAspects.Venom, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Drive Venom Madra down the right arm in a piercing toxic lance.", WaterStrikerPath),
        new("venom-toxic-coil", "Toxic Coil", AuraAspects.Venom, TechniqueTypes.Enforcer, EnforcerTargets.Arms, ForgerShapes.None,
            "Coil Venom Madra around the arms so strikes leave lingering poison.", ForceEnforcerPath),
        new("venom-bile-orb", "Bile Orb", AuraAspects.Venom, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Forge a dripping orb of condensed Venom Madra off the lower hand.", LifeForgerPath),
        new("venom-serpent-grove", "Serpent Grove", AuraAspects.Venom, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Spiral sigil awakening ambient Venom Vital Aura into a toxic grove (requires Venom aura!).", WaterRulerPath),

        // --- HEAT (Heaven's Glory) ---
        new("heat-glory-beam", "Glory Beam", AuraAspects.Heat, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Channel scorching Heat Madra up the spine into a golden burning beam.", FireStrikerPath),
        new("heat-forge-cloak", "Forge Cloak", AuraAspects.Heat, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Circulate Heat Madra through the torso like a living forge-fire.", FireEnforcerPath),
        new("heat-golden-glass", "Golden Glass Pane", AuraAspects.Heat, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Forge a pane of golden glass Heat Madra that burns what strikes it.", FireForgerPath),
        new("heat-solar-furnace", "Solar Furnace", AuraAspects.Heat, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "5-point heat star commanding ambient Heat Vital Aura into a furnace storm (requires Heat aura!).", FireRulerPath),

        // --- Sacred Valley clan / school signature names (Path identity; reuse proven geometries) ---
        new("wei-foxfire-flash", "Foxfire Flash", AuraAspects.Light, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Wei Clan signature: a dazzling Light flash down the arm that blinds as it strikes.", FireStrikerPath),
        new("wei-whisper-veil", "Whisper Veil", AuraAspects.Dreams, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Wei Clan signature: forge a Dreams veil that twists light and sound around you.", WindForgerPath),
        new("wei-white-fox-mirage", "White Fox Mirage", AuraAspects.Dreams, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Wei Clan signature: Path of the White Fox body mirage that misdirects incoming strikes.", PureEnforcerPath),

        new("li-serpents-fang", "Li Serpent's Fang", AuraAspects.Venom, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Li Clan signature: a venomous fang-strike channelled through the right arm.", WaterStrikerPath),
        new("li-toxic-coil", "Li Toxic Coil", AuraAspects.Venom, TechniqueTypes.Enforcer, EnforcerTargets.Arms, ForgerShapes.None,
            "Li Clan signature: serpent-coil Venom enforcement that poisons on contact.", ForceEnforcerPath),
        new("li-venom-orb", "Li Venom Seed", AuraAspects.Venom, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Li Clan signature: a seed-like Venom orb recalling the clan's serpent-tree symbol.", LifeForgerPath),

        new("kazan-stone-hammer", "Mountain's Hammer", AuraAspects.Earth, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Kazan Clan signature: Path of the Mountain's Heart — drive Earth Madra into a seismic hammer.", EarthStrikerPath),
        new("kazan-titans-shell", "Mountain's Heart Shell", AuraAspects.Earth, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Kazan Clan signature: stone-wall enforcement that hardens the whole body.", EarthEnforcerPath),
        new("kazan-obsidian-bulwark", "Heartstone Bulwark", AuraAspects.Earth, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Kazan Clan signature: forge a dense stone beast-wall from Earth Madra.", EarthForgerPath),
        new("kazan-tectonic-quake", "Venture Quake", AuraAspects.Earth, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Kazan Clan signature: command Earth aura around Mount Venture into a localized quake.", EarthRulerPath),

        new("heavens-glory-beam", "Heaven's Glory Beam", AuraAspects.Light, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Heaven's Glory signature: a burning beam of Light Madra from Mount Samara's teachings.", FireStrikerPath),
        new("heavens-glory-solar-cloak", "Glory Solar Cloak", AuraAspects.Heat, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Heaven's Glory signature: Heat enforcement that forges the body like golden glass.", FireEnforcerPath),
        new("heavens-glory-golden-glass", "Pane of Golden Glass", AuraAspects.Heat, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Heaven's Glory signature: forge a burning pane of golden glass Heat Madra.", FireForgerPath),

        new("golden-sword-rippling", "Goldsteel Ripple", AuraAspects.Sword, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Golden Sword signature: enforce a goldsteel slash through Sword Madra.", SwordStrikerPath),
        new("golden-sword-dancers-grip", "Goldsteel Grip", AuraAspects.Sword, TechniqueTypes.Enforcer, EnforcerTargets.Arms, ForgerShapes.None,
            "Golden Sword signature: arm enforcement for close-combat goldsteel blades.", SwordEnforcerPath),
        new("golden-sword-spirit-blade", "Goldsteel Spirit Blade", AuraAspects.Sword, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Blade,
            "Golden Sword signature: forge a tall goldsteel spirit blade.", SwordForgerPath),

        new("fallen-leaf-vital-pulse", "Fallen Leaf Pulse", AuraAspects.Life, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Fallen Leaf signature: Life Madra that knits wounds and withers living foes.", LifeStrikerPath),
        new("fallen-leaf-verdant-surge", "Sacred Grove Surge", AuraAspects.Life, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Fallen Leaf signature: restorative Life loops that also hasten nearby growth.", LifeEnforcerPath),
        new("fallen-leaf-blossom", "Spirit-Fruit Blossom", AuraAspects.Life, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Fallen Leaf signature: forge a spirit-fruit Life orb of the Yoma groves.", LifeForgerPath),

        new("holy-wind-gale-cutter", "Holy Gale Cutter", AuraAspects.Wind, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Holy Wind signature: a sudden Wind slash carrying Light-edged pressure.", WindStrikerPath),
        new("holy-wind-whisper-step", "Storm Whisper Step", AuraAspects.Wind, TechniqueTypes.Enforcer, EnforcerTargets.Legs, ForgerShapes.None,
            "Holy Wind signature: Wind leg coils that arrive like a sudden squall.", WindEnforcerPath),
        new("holy-wind-tempest-domain", "Unnatural Tempest", AuraAspects.Wind, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Holy Wind signature: twin-cyclone domain that twists local weather (requires Wind aura!).", WindRulerPath)
    ];

    private static readonly Dictionary<string, TechniqueBlueprint> ById =
        All.ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);

    public static TechniqueBlueprint? GetById(string? id) =>
        !string.IsNullOrWhiteSpace(id) && ById.TryGetValue(id.Trim(), out var bp) ? bp : null;

    /// <summary>
    /// Returns starter blueprints strictly matching the given single aspect,
    /// with waypoints personalized to the character's <see cref="PersonalPathSignature"/>.
    /// </summary>
    public static IReadOnlyList<TechniqueBlueprint> GetPersonalizedForCharacter(
        string aspect,
        PersonalPathSignature signature) =>
        GetPersonalizedForAspects([AuraAspects.Normalize(aspect)], signature);

    /// <summary>
    /// Returns starter blueprints strictly filtered to the affinities present in the character's active core
    /// (never showing skills for affinities the core does not possess), personalized to <paramref name="signature"/>.
    /// </summary>
    public static IReadOnlyList<TechniqueBlueprint> GetPersonalizedForAspects(
        IEnumerable<string> coreAspects,
        PersonalPathSignature signature,
        IEnumerable<string>? extraBlueprintIds = null)
    {
        var allowed = new HashSet<string>(
            coreAspects.Where(AuraAspects.IsValid).Select(AuraAspects.Normalize),
            StringComparer.OrdinalIgnoreCase);

        if (allowed.Count == 0)
        {
            allowed.Add(AuraAspects.Pure);
        }

        var selected = new Dictionary<string, TechniqueBlueprint>(StringComparer.OrdinalIgnoreCase);

        foreach (var blueprint in All.Where(b => allowed.Contains(b.Aspect)))
        {
            selected[blueprint.Id] = blueprint;
        }

        // Affiliation signatures stay visible early (Path identity) even while the core is still Pure.
        // Casting remains gated by owned aspect weight in TickEngine — climb-first, no formula rewrite.
        if (extraBlueprintIds is not null)
        {
            foreach (var id in extraBlueprintIds)
            {
                var bp = GetById(id);
                if (bp is not null)
                {
                    selected[bp.Id] = bp;
                }
            }
        }

        return selected.Values
            .Select(b => b with { CanonicalPoints = signature.PersonalizePath(b.CanonicalPoints) })
            .ToArray();
    }
}
