using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Code-side mundane craft recipe catalog (combine + process). Soulsmithing stays elsewhere.
/// Condensed Stone is intentionally never an input — use Rough Stone / future refined metal.
/// </summary>
public static class CraftRecipeCatalog
{
    /// <summary>Processed timber boards used by early wood combines.</summary>
    public const string WoodPlankId = "wood-plank";

    /// <summary>Placeholder metal scrap until an ore→bar pipeline exists.</summary>
    public const string ScrapMetalId = "scrap-metal";

    private static readonly CraftRecipeDefinition[] Recipes =
    [
        // --- Bootstrap: hand-lash a rough workbench so a fresh character can start with zero stations ---
        new(
            Id: "combine-rough-workbench",
            Name: "Lash Rough Workbench",
            Description: "Bind Cut Wood with cordage into a portable workbench kit. Place it in the world to open station crafts.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 5),
                new CraftIngredient("cordage", 2)
            ],
            Outputs:
            [
                new CraftIngredient(CraftStationKitCatalog.WorkbenchKitId, 1)
            ],
            RequiredStationKind: CraftStationKinds.None,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 3.2f,
            SortOrder: 5),

        new(
            Id: "process-cut-wood-planks",
            Name: "Saw Planks",
            Description: "Rip Cut Wood into planks at a sawmill.",
            Kind: CraftRecipeKinds.Process,
            SkillActionKind: SkillActionKinds.ProcessWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 2)
            ],
            Outputs:
            [
                new CraftIngredient(WoodPlankId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Sawmill,
            AllowsHandCraft: false,
            StationSpeedBonus: 0.2f,
            StationQualityBonus: 0.1f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.2f,
            SortOrder: 10),

        new(
            Id: "process-plank-pegs",
            Name: "Whittle Wooden Pegs",
            Description: "Carve fastening pegs from a plank by hand — useful bindings for later station frames.",
            Kind: CraftRecipeKinds.Process,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(WoodPlankId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(FloraCatalog.WoodenPegsId, 4)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.25f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 1.6f,
            SortOrder: 15),

        new(
            Id: "combine-plank-bucket",
            Name: "Assemble Wooden Bucket",
            Description: "Fit planks and fiber into a bucket at a workbench.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(WoodPlankId, 2),
                new CraftIngredient(ResourceDropRules.PlantFiberId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.WoodenBucketId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 3f,
            SortOrder: 20),

        new(
            Id: "combine-sawmill-kit",
            Name: "Frame Sawmill",
            Description: "Build a portable sawmill frame at a workbench from timber, cordage bindings, and scrap fittings.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 6),
                new CraftIngredient("cordage", 2),
                new CraftIngredient(ScrapMetalId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(CraftStationKitCatalog.SawmillKitId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 4f,
            SortOrder: 25),

        new(
            Id: "combine-forge-kit",
            Name: "Stack Field Forge",
            Description: "Stack rough stone, scrap, and charcoal into a portable forge kit at a workbench.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftStone,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.RoughStoneId, 4),
                new CraftIngredient(ScrapMetalId, 2),
                new CraftIngredient(ResourceDropRules.CharcoalId, 1),
                new CraftIngredient(ResourceDropRules.CutWoodId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(CraftStationKitCatalog.ForgeKitId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 4.2f,
            SortOrder: 28),

        new(
            Id: "combine-scrap-hammer",
            Name: "Forge Iron Hammer",
            Description: "Haft scrap metal onto a timber handle at a forge.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ScrapMetalId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.IronHammerId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            StationSpeedBonus: 0.3f,
            StationQualityBonus: 0.15f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 3.5f,
            SortOrder: 30),

        new(
            Id: "combine-scrap-shovel",
            Name: "Forge Iron Shovel",
            Description: "Shape a digging blade from scrap and seat it on a timber haft at a forge.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ScrapMetalId, 2)
            ],
            Outputs:
            [
                new CraftIngredient("iron-shovel", 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.8f,
            SortOrder: 32),

        new(
            Id: "combine-scrap-pickaxe",
            Name: "Forge Quarry Pickaxe",
            Description: "Forge a heavy pick head and bind it to a timber handle.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ScrapMetalId, 2),
                new CraftIngredient(ResourceDropRules.RoughStoneId, 1)
            ],
            Outputs:
            [
                new CraftIngredient("quarry-pickaxe", 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 4.2f,
            SortOrder: 34),

        new(
            Id: "process-fiber-cordage",
            Name: "Twist Cordage",
            Description: "Spin plant fiber into cordage by hand — a workbench makes it faster and cleaner.",
            Kind: CraftRecipeKinds.Process,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.PlantFiberId, 3)
            ],
            Outputs:
            [
                new CraftIngredient("cordage", 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.3f,
            StationQualityBonus: 0.12f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 1.8f,
            SortOrder: 40),

        new(
            Id: "combine-herb-salve",
            Name: "Mix Herb Poultice",
            Description: "Crush herb leaves with fiber into a simple healing salve. Hand-workable; a workbench helps.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(FloraCatalog.HerbLeafId, 2),
                new CraftIngredient(ResourceDropRules.PlantFiberId, 1)
            ],
            Outputs:
            [
                new CraftIngredient("healing-salve", 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.2f,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 2.4f,
            SortOrder: 45),

        // Discovery-flagged — find by staging inputs in workbench storage.
        new(
            Id: "combine-fine-haft",
            Name: "Fine Weapon Haft",
            Description: "A quieter carpentry pattern for later tool quality work.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(WoodPlankId, 1),
                new CraftIngredient("cordage", 2)
            ],
            Outputs:
            [
                new CraftIngredient("weapon-haft", 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 5f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 4f,
            SortOrder: 200),

        new(
            Id: "combine-hafted-spear",
            Name: "Seat Spearhead",
            Description: "Seat scrap onto a fine haft for a thrusting spear. Discover by staging mats at a forge.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient("weapon-haft", 1),
                new CraftIngredient(ScrapMetalId, 1)
            ],
            Outputs:
            [
                new CraftIngredient("iron-spear", 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 4f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 4.5f,
            SortOrder: 210),

        new(
            Id: "combine-scrap-hatchet",
            Name: "Forge Iron Hatchet",
            Description: "Shape a light chopping axe from scrap and timber at a forge.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ScrapMetalId, 1)
            ],
            Outputs:
            [
                new CraftIngredient("iron-hatchet", 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.4f,
            SortOrder: 36),

        new(
            Id: "combine-scrap-mace",
            Name: "Forge Iron Mace",
            Description: "Bind a blunt Force head onto timber — short reach, solid crush.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ScrapMetalId, 2),
                new CraftIngredient(ResourceDropRules.RoughStoneId, 1)
            ],
            Outputs:
            [
                new CraftIngredient("iron-mace", 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 3.8f,
            SortOrder: 38),

        new(
            Id: "combine-scrap-daggers",
            Name: "Forge Twin Daggers",
            Description: "Pair short blades for fast Stab and positional Backstab.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ScrapMetalId, 2),
                new CraftIngredient("cordage", 1)
            ],
            Outputs:
            [
                new CraftIngredient("twin-iron-daggers", 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 3.6f,
            SortOrder: 37),

        new(
            Id: "combine-scrap-greatsword",
            Name: "Forge Iron Greatsword",
            Description: "A long, heavy blade — high smash damage with a slow recovery.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 2),
                new CraftIngredient(ScrapMetalId, 3)
            ],
            Outputs:
            [
                new CraftIngredient("iron-greatsword", 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 4f,
            DefaultCastSeconds: 4.8f,
            SortOrder: 39),

        new(
            Id: "combine-hafted-cleaver",
            Name: "Seat Cleaver Head",
            Description: "Seat a wide chopping head on a fine haft for sweeping Cleaves. Discover at the forge.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient("weapon-haft", 1),
                new CraftIngredient(ScrapMetalId, 2)
            ],
            Outputs:
            [
                new CraftIngredient("iron-cleaver", 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 5f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 4.6f,
            SortOrder: 220),

        // --- Farm tools ---
        new(
            Id: "combine-scrap-axe",
            Name: "Forge Iron Axe",
            Description: "Shape a proper felling axe at the forge — better timber yield than a hatchet.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ScrapMetalId, 2)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.IronAxeId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 4f,
            SortOrder: 42),

        new(
            Id: "combine-scrap-hoe",
            Name: "Forge Iron Hoe",
            Description: "Forge a tilling blade and seat it on timber for Farming labor.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ScrapMetalId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.IronHoeId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.4f,
            SortOrder: 43),

        new(
            Id: "combine-scrap-sickle",
            Name: "Forge Iron Sickle",
            Description: "Curve scrap into a reaping sickle for grain and soft brush.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ScrapMetalId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.IronSickleId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.5f,
            SortOrder: 44),

        new(
            Id: "combine-scrap-scythe",
            Name: "Forge Iron Scythe",
            Description: "Long reaping blade for better grain yields. Soft Farming familiarity helps at the forge.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 2),
                new CraftIngredient(ScrapMetalId, 2)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.IronScytheId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 4f,
            DefaultCastSeconds: 4.4f,
            SortOrder: 45),

        new(
            Id: "combine-scrap-butcher-knife",
            Name: "Forge Butchering Knife",
            Description: "A short dressing blade for carcasses. Hunting line — wildlife comes later.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ScrapMetalId, 1),
                new CraftIngredient("cordage", 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.ButcheringKnifeId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.2f,
            SortOrder: 46),

        // --- Compost + kitchen / tonic stubs ---
        new(
            Id: "combine-basic-compost",
            Name: "Heap Compost",
            Description: "Mix dirt, fiber, and herb leaves into compost for cooking and alchemy.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.DirtId, 2),
                new CraftIngredient(ResourceDropRules.PlantFiberId, 2),
                new CraftIngredient(FloraCatalog.HerbLeafId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.CompostId, 2)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.25f,
            StationQualityBonus: 0.1f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.8f,
            SortOrder: 50),

        new(
            Id: "combine-rich-compost",
            Name: "Age Rich Compost",
            Description: "Fold more herbs into compost and let the pile settle. Discover by staging mats at a workbench.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CompostId, 2),
                new CraftIngredient(FloraCatalog.HerbLeafId, 2),
                new CraftIngredient(ResourceDropRules.DirtId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.RichCompostId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 4f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 4f,
            SortOrder: 230),

        new(
            Id: "combine-simple-stew",
            Name: "Simmer Simple Stew",
            Description: "Grain, meat, and compost into a filling stew. Workbench kitchen work.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.GrainSheafId, 1),
                new CraftIngredient(ResourceDropRules.RawMeatId, 1),
                new CraftIngredient(ResourceDropRules.CompostId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.SimpleStewId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.5f,
            SortOrder: 52),

        new(
            Id: "combine-herb-tonic",
            Name: "Steep Herb Tonic",
            Description: "Steep herbs in compost liquor with spirit water. Soft alchemy — not a true elixir.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftPotion,
            Inputs:
            [
                new CraftIngredient(FloraCatalog.HerbLeafId, 2),
                new CraftIngredient(ResourceDropRules.CompostId, 1),
                new CraftIngredient("spirit-water-flask", 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.HerbTonicId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 3.8f,
            SortOrder: 54),

        new(
            Id: "combine-rich-herb-tonic",
            Name: "Steep Verdant Tonic",
            Description: "Rich compost deepens the Life tinge. Discover by staging mats at a workbench.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftPotion,
            Inputs:
            [
                new CraftIngredient(FloraCatalog.HerbLeafId, 3),
                new CraftIngredient(ResourceDropRules.RichCompostId, 1),
                new CraftIngredient("spirit-water-flask", 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.HerbTonicId, 2)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 5f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 4.5f,
            SortOrder: 240)
    ];

    private static readonly System.Text.Json.JsonSerializerOptions DiscoveryJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Dictionary<string, CraftRecipeDefinition> ById =
        Recipes.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<CraftRecipeDefinition> AllRecipes => Recipes;

    public static CraftRecipeDefinition? GetRecipe(string? recipeId) =>
        !string.IsNullOrWhiteSpace(recipeId) && ById.TryGetValue(recipeId.Trim(), out var recipe)
            ? recipe
            : null;

    /// <summary>
    /// Soft skill gate only (no discovery). Used for admin listing state badges.
    /// </summary>
    public static bool PassesSoftSkillGate(PlayerCharacter character, CraftRecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(recipe);
        SkillCatalog.EnsurePlayerSkills(character);

        var binding = SkillCatalog.GetActionBinding(recipe.SkillActionKind);
        if (binding is null)
        {
            return true;
        }

        var level = SkillRules.GetSkillValue(character, binding.PrimarySkillId);
        return level + 0.001f >= recipe.SoftGateSkillLevel;
    }

    /// <summary>True when the recipe does not require discovery, or the id is in the discovered set.</summary>
    public static bool IsRecipeDiscovered(
        CraftRecipeDefinition recipe,
        IReadOnlySet<string>? discoveredRecipeIds = null)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        if (!recipe.RequiresDiscovery)
        {
            return true;
        }

        discoveredRecipeIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return discoveredRecipeIds.Contains(recipe.Id);
    }

    /// <summary>
    /// Soft skill gate + discovery filter. Item checks belong to the caller (inventory-aware listing).
    /// </summary>
    public static bool PassesSkillAndDiscovery(
        PlayerCharacter character,
        CraftRecipeDefinition recipe,
        IReadOnlySet<string>? discoveredRecipeIds = null)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(recipe);
        return IsRecipeDiscovered(recipe, discoveredRecipeIds)
            && PassesSoftSkillGate(character, recipe);
    }

    /// <summary>
    /// Recipes visible after soft gate + discovery (item filter applied by TickEngine).
    /// </summary>
    public static IReadOnlyList<CraftRecipeDefinition> GetSkillVisibleRecipes(
        PlayerCharacter character,
        IReadOnlySet<string>? discoveredRecipeIds = null) =>
        Recipes
            .Where(r => PassesSkillAndDiscovery(character, r, discoveredRecipeIds))
            .OrderBy(r => r.SortOrder)
            .ThenBy(r => r.Name)
            .ToArray();

    /// <summary>
    /// Craft-book candidate list. Admins get every catalog recipe (visibility only);
    /// non-admins keep soft gate + discovery filtering.
    /// </summary>
    public static IReadOnlyList<CraftRecipeDefinition> GetListingRecipes(
        PlayerCharacter character,
        IReadOnlySet<string>? discoveredRecipeIds = null,
        bool revealAllForAdmin = false)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (revealAllForAdmin)
        {
            return Recipes
                .OrderBy(r => r.SortOrder)
                .ThenBy(r => r.Name)
                .ToArray();
        }

        return GetSkillVisibleRecipes(character, discoveredRecipeIds);
    }

    /// <summary>Legacy helper: skill/discovery only (no item filter).</summary>
    public static IReadOnlyList<CraftRecipeDefinition> GetVisibleRecipes(
        PlayerCharacter character,
        IReadOnlySet<string>? discoveredRecipeIds = null) =>
        GetSkillVisibleRecipes(character, discoveredRecipeIds);

    public static HashSet<string> ParseDiscoveredRecipeIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var list = System.Text.Json.JsonSerializer.Deserialize<List<string>>(json, DiscoveryJsonOptions);
            return list is null
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(
                    list.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()),
                    StringComparer.OrdinalIgnoreCase);
        }
        catch (System.Text.Json.JsonException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static string SerializeDiscoveredRecipeIds(IEnumerable<string> recipeIds)
    {
        var ordered = recipeIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return System.Text.Json.JsonSerializer.Serialize(ordered, DiscoveryJsonOptions);
    }

    public static IReadOnlySet<string> GetDiscoveredRecipeIds(PlayerCharacter character)
    {
        ArgumentNullException.ThrowIfNull(character);
        return ParseDiscoveredRecipeIds(character.DiscoveredRecipesJson);
    }

    /// <summary>
    /// Marks a recipe discovered on the character. Returns true when the id was newly added.
    /// </summary>
    public static bool TryMarkDiscovered(PlayerCharacter character, string recipeId)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (string.IsNullOrWhiteSpace(recipeId) || GetRecipe(recipeId) is null)
        {
            return false;
        }

        var set = ParseDiscoveredRecipeIds(character.DiscoveredRecipesJson);
        if (!set.Add(recipeId.Trim()))
        {
            return false;
        }

        character.DiscoveredRecipesJson = SerializeDiscoveredRecipeIds(set);
        return true;
    }

    /// <summary>
    /// Recipes whose full input set is present in <paramref name="stationItemCounts"/> and whose
    /// required station matches <paramref name="stationKind"/>. Soft skill gate still applies.
    /// </summary>
    public static IReadOnlyList<CraftRecipeDefinition> MatchRecipesInStationStorage(
        PlayerCharacter character,
        string? stationKind,
        IReadOnlyDictionary<string, int> stationItemCounts)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(stationItemCounts);
        var kind = CraftStationKinds.Normalize(stationKind);
        if (!CraftStationKinds.IsStation(kind))
        {
            return Array.Empty<CraftRecipeDefinition>();
        }

        SkillCatalog.EnsurePlayerSkills(character);
        var matches = new List<CraftRecipeDefinition>();
        foreach (var recipe in Recipes)
        {
            if (!string.Equals(
                    CraftStationKinds.Normalize(recipe.RequiredStationKind),
                    kind,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var binding = SkillCatalog.GetActionBinding(recipe.SkillActionKind);
            if (binding is not null)
            {
                var level = SkillRules.GetSkillValue(character, binding.PrimarySkillId);
                if (level + 0.001f < recipe.SoftGateSkillLevel)
                {
                    continue;
                }
            }

            var hasAll = recipe.Inputs.All(input =>
                stationItemCounts.TryGetValue(input.ItemDefinitionId, out var qty) &&
                qty >= input.Quantity);
            if (!hasAll)
            {
                continue;
            }

            matches.Add(recipe);
        }

        return matches;
    }
}
