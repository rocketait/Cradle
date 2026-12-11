namespace Game.Core.Models;

/// <summary>
/// Curated starter Sacred Arts technique blueprints across all 8 aspects and 4 technique classes.
/// Each blueprint stores a canonical Paper Doll path that is automatically personalized per character
/// via <see cref="PersonalPathSignature.PersonalizePath"/> so every player's ideal path is unique.
/// </summary>
public static class TechniqueCatalog
{
    // --- Reusable Canonical Paper Doll Path Templates (normalized coordinates centered on core 0,0) ---

    // Striker: Core -> Shoulder -> Down Right Arm -> Out Palm
    private static readonly PathPoint[] RightArmStrikerPath =
    [
        new(0.00f, 0.00f), new(0.14f, -0.22f), new(0.32f, -0.46f),
        new(0.46f, -0.34f), new(0.56f, -0.14f), new(0.66f, 0.06f), new(0.74f, 0.16f)
    ];

    // Striker (Dual / Arc): Core -> Left Shoulder -> Left Palm
    private static readonly PathPoint[] LeftArmStrikerPath =
    [
        new(0.00f, 0.00f), new(-0.14f, -0.22f), new(-0.32f, -0.46f),
        new(-0.46f, -0.34f), new(-0.58f, -0.12f), new(-0.68f, 0.08f), new(-0.75f, 0.17f)
    ];

    // Enforcer (Legs - Speed): Core -> Down & looping tightly around both legs
    private static readonly PathPoint[] LegsEnforcerPath =
    [
        new(0.00f, 0.08f), new(-0.18f, 0.44f), new(-0.28f, 0.74f), new(-0.24f, 1.02f),
        new(-0.10f, 0.94f), new(-0.12f, 0.56f), new(0.12f, 0.56f), new(0.28f, 0.76f),
        new(0.24f, 1.04f), new(0.10f, 0.92f), new(0.16f, 0.48f), new(0.00f, 0.24f)
    ];

    // Enforcer (Arms - Strike Power): Core -> Looping tight coils around right arm
    private static readonly PathPoint[] ArmsEnforcerPath =
    [
        new(0.00f, 0.00f), new(0.28f, -0.40f), new(0.46f, -0.42f), new(0.58f, -0.18f),
        new(0.68f, 0.08f), new(0.54f, 0.12f), new(0.42f, -0.14f), new(0.52f, -0.34f),
        new(0.64f, -0.06f), new(0.46f, -0.22f), new(0.32f, -0.40f)
    ];

    // Enforcer (Full Body Cloak): Core -> Tight body circuit looping torso & shoulders
    private static readonly PathPoint[] FullBodyEnforcerPath =
    [
        new(0.00f, 0.00f), new(0.24f, -0.18f), new(0.26f, -0.48f), new(0.00f, -0.58f),
        new(-0.26f, -0.48f), new(-0.26f, 0.06f), new(-0.22f, 0.36f), new(0.00f, 0.40f),
        new(0.24f, 0.32f), new(0.26f, -0.08f), new(0.06f, -0.34f), new(-0.16f, -0.10f), new(0.00f, 0.05f)
    ];

    // Forger (Blade / Spear): Exits right hand into outer right space and traces a long forged blade
    private static readonly PathPoint[] ForgerBladePath =
    [
        new(0.00f, 0.00f), new(0.36f, -0.38f), new(0.64f, 0.02f),
        new(0.84f, -0.12f), new(0.96f, -0.42f), new(1.06f, -0.78f),
        new(0.98f, -0.84f), new(0.86f, -0.46f), new(0.78f, -0.16f)
    ];

    // Forger (Shield / Dome): Exits above/right off-body and forms a large protective shield ring
    private static readonly PathPoint[] ForgerShieldPath =
    [
        new(0.00f, 0.00f), new(0.36f, -0.42f), new(0.68f, -0.22f),
        new(0.86f, -0.52f), new(1.06f, -0.26f), new(1.10f, 0.14f),
        new(0.92f, 0.44f), new(0.66f, 0.30f), new(0.64f, -0.12f), new(0.84f, -0.48f)
    ];

    // Forger (Orb / Blossom): Exits off left hand and forms a compact glowing orb off-body
    private static readonly PathPoint[] ForgerOrbPath =
    [
        new(0.00f, 0.00f), new(-0.36f, -0.38f), new(-0.74f, 0.06f),
        new(-0.92f, -0.10f), new(-1.08f, 0.04f), new(-1.04f, 0.24f),
        new(-0.86f, 0.26f), new(-0.76f, 0.08f), new(-0.90f, -0.08f)
    ];

    // Ruler: Wide intricate star/vortex sigil spanning the outer ambient aura field around the whole body
    private static readonly PathPoint[] RulerDomainPath = BuildRulerSigil();

    private static PathPoint[] BuildRulerSigil()
    {
        var pts = new List<PathPoint> { new(0f, 0f), new(0f, -0.55f), new(0f, -1.04f) };
        const int steps = 28;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var angle = -MathF.PI / 2f + t * MathF.Tau * 2.15f;
            var r = 0.88f + 0.18f * MathF.Sin(t * MathF.Tau * 4f);
            pts.Add(new PathPoint(
                MathF.Round(MathF.Cos(angle) * r, 3),
                MathF.Round(MathF.Sin(angle) * r, 3)));
        }
        return pts.ToArray();
    }

    public static IReadOnlyList<TechniqueBlueprint> All { get; } =
    [
        // --- PURE (No Ruler since Pure Vital Aura does not exist in the world) ---
        new("pure-empty-palm", "Empty Palm", AuraAspects.Pure, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Channel Pure Madra straight down your right arm to strike through an opponent's core.", RightArmStrikerPath),
        new("pure-soul-cloak", "Soul Cloak", AuraAspects.Pure, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Loop Pure Madra around your torso for smooth speed and reduced Channel Strain.", FullBodyEnforcerPath),
        new("pure-hollow-aegis", "Hollow Aegis", AuraAspects.Pure, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Extend Pure Madra off-body and forge a clear, resilient defensive barrier.", ForgerShieldPath),

        // --- FIRE ---
        new("fire-dragons-breath", "Dragon's Breath", AuraAspects.Fire, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Drive scorching Fire Madra down your right arm into a searing beam.", RightArmStrikerPath),
        new("fire-burning-cloak", "Burning Cloak", AuraAspects.Fire, TechniqueTypes.Enforcer, EnforcerTargets.Legs, ForgerShapes.None,
            "Coil explosive Fire Madra around your legs for blazing movement bursts.", LegsEnforcerPath),
        new("fire-ember-lance", "Ember Lance", AuraAspects.Fire, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Blade,
            "Shape condensed Fire Madra off-body into a jagged spear of solid flame.", ForgerBladePath),
        new("fire-void-dragons-dance", "Void Dragon's Dance", AuraAspects.Fire, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Intricate outer sigil that ignites surrounding Fire Vital Aura into a massive storm (requires Fire aura!).", RulerDomainPath),

        // --- WATER ---
        new("water-tidal-lance", "Tidal Lance", AuraAspects.Water, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Pressurize Water Madra down the arm into a high-velocity torrent.", RightArmStrikerPath),
        new("water-flowing-current", "Flowing Current", AuraAspects.Water, TechniqueTypes.Enforcer, EnforcerTargets.Legs, ForgerShapes.None,
            "Wrap your legs in smooth Water loops to glide across terrain rapidly.", LegsEnforcerPath),
        new("water-frost-mirror", "Frost Mirror", AuraAspects.Water, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Forge a gleaming reflective Water shield outside your body.", ForgerShieldPath),
        new("water-maelstrom-surge", "Maelstrom Surge", AuraAspects.Water, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Command local Water Vital Aura into a crushing whirlpool domain (requires Water aura!).", RulerDomainPath),

        // --- WIND ---
        new("wind-gale-cutter", "Gale Cutter", AuraAspects.Wind, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Whip Wind Madra down your left arm into a slicing crescent gale.", LeftArmStrikerPath),
        new("wind-whisper-step", "Whisper Step", AuraAspects.Wind, TechniqueTypes.Enforcer, EnforcerTargets.Legs, ForgerShapes.None,
            "Spin buoyant Wind coils around your legs for effortless high speed.", LegsEnforcerPath),
        new("wind-cyclone-orb", "Cyclone Orb", AuraAspects.Wind, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Compress Wind Madra off-body into a hovering vortex sphere.", ForgerOrbPath),
        new("wind-tempest-domain", "Tempest Domain", AuraAspects.Wind, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Weave an outer tempest sigil to turn local Wind Vital Aura into a howling vortex (requires Wind aura!).", RulerDomainPath),

        // --- EARTH ---
        new("earth-stone-hammer", "Stone Hammer", AuraAspects.Earth, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Channel dense Earth Madra down your right arm for a heavy shockwave.", RightArmStrikerPath),
        new("earth-titans-shell", "Titan's Shell", AuraAspects.Earth, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Anchor Earth Madra in a full-body loop to harden your channels against strain.", FullBodyEnforcerPath),
        new("earth-obsidian-bulwark", "Obsidian Bulwark", AuraAspects.Earth, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Forge a towering stone barrier outside your body.", ForgerShieldPath),
        new("earth-tectonic-quake", "Tectonic Quake", AuraAspects.Earth, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Command ambient Earth Vital Aura to shatter the ground in a wide radius (requires Earth aura!).", RulerDomainPath),

        // --- LIFE ---
        new("life-vital-pulse", "Vital Pulse", AuraAspects.Life, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Project a concentrated ray of vibrant Life Madra from your palm.", RightArmStrikerPath),
        new("life-verdant-surge", "Verdant Surge", AuraAspects.Life, TechniqueTypes.Enforcer, EnforcerTargets.FullBody, ForgerShapes.None,
            "Circulate restorative Life loops through your whole body to soothe strain.", FullBodyEnforcerPath),
        new("life-blossom", "Life Blossom", AuraAspects.Life, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Orb,
            "Forge a radiant Life Orb off-body that pulses gently in the world.", ForgerOrbPath),
        new("life-blooming-sanctuary", "Blooming Sanctuary", AuraAspects.Life, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Awaken surrounding Life Vital Aura into an expansive emerald sanctuary (requires Life aura!).", RulerDomainPath),

        // --- SWORD ---
        new("sword-rippling-sword", "Rippling Sword", AuraAspects.Sword, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Snap razor Sword Madra down your arm to unleash a slashing wave.", RightArmStrikerPath),
        new("sword-blade-dancers-grip", "Blade Dancer's Grip", AuraAspects.Sword, TechniqueTypes.Enforcer, EnforcerTargets.Arms, ForgerShapes.None,
            "Coil keen Sword Madra around your arms to amplify strikes and slash speed.", ArmsEnforcerPath),
        new("sword-spirit-blade", "Forged Spirit Blade", AuraAspects.Sword, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Blade,
            "Extend Sword Madra past your hand to forge a hovering spirit blade.", ForgerBladePath),
        new("sword-endless-sword", "Endless Sword", AuraAspects.Sword, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Resonate with ambient Sword Vital Aura to turn every edge in the area lethal (requires Sword aura!).", RulerDomainPath),

        // --- FORCE ---
        new("force-kinetic-palm", "Kinetic Palm", AuraAspects.Force, TechniqueTypes.Striker, EnforcerTargets.None, ForgerShapes.None,
            "Drive concentrated Force Madra down your arm into a concussive shockwave.", RightArmStrikerPath),
        new("force-crushing-impact", "Crushing Impact", AuraAspects.Force, TechniqueTypes.Enforcer, EnforcerTargets.Arms, ForgerShapes.None,
            "Coil kinetic Force loops around your arms for devastating strikes.", ArmsEnforcerPath),
        new("force-aegis-prism", "Aegis Prism", AuraAspects.Force, TechniqueTypes.Forger, EnforcerTargets.None, ForgerShapes.Shield,
            "Forge a translucent violet Force shield in front of your body.", ForgerShieldPath),
        new("force-gravity-crush", "Gravity Crush", AuraAspects.Force, TechniqueTypes.Ruler, EnforcerTargets.None, ForgerShapes.None,
            "Command surrounding Force Vital Aura to crush the entire area downward (requires Force aura!).", RulerDomainPath)
    ];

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
        PersonalPathSignature signature)
    {
        var allowed = new HashSet<string>(
            coreAspects.Where(AuraAspects.IsValid).Select(AuraAspects.Normalize),
            StringComparer.OrdinalIgnoreCase);

        if (allowed.Count == 0)
        {
            allowed.Add(AuraAspects.Pure);
        }

        return All
            .Where(b => allowed.Contains(b.Aspect))
            .Select(b => b with { CanonicalPoints = signature.PersonalizePath(b.CanonicalPoints) })
            .ToArray();
    }
}
