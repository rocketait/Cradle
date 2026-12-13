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

        new(
            Id: "combine-lead-rope",
            Name: "Braid Lead Rope",
            Description: "Twist cordage into a livestock lead rope. Lead animals or hitch them to a Hitch Post.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient("cordage", 2)
            ],
            Outputs:
            [
                new CraftIngredient(DomesticAnimalCatalog.LeadRopeId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.2f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.2f,
            SortOrder: 48),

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
            Description: "Grain, meat, and compost in a cooking pot. Pot returns with the stew.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.GrainSheafId, 1),
                new CraftIngredient(ResourceDropRules.RawMeatId, 1),
                new CraftIngredient(ResourceDropRules.CompostId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.CookingPotId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.SimpleStewId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.CookingPotId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.25f,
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
            SortOrder: 240),

        // --- Cooking loop ---
        new(
            Id: "combine-trail-bread",
            Name: "Bake Trail Bread",
            Description: "Grain and compost into dense trail bread. Cooking pot returns.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.GrainSheafId, 2),
                new CraftIngredient(ResourceDropRules.CompostId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.CookingPotId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.TrailBreadId, 2),
                new CraftIngredient(ValleyCraftExpansionCatalog.CookingPotId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.2f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 3.0f,
            SortOrder: 56),

        new(
            Id: "combine-roasted-meat",
            Name: "Roast Meat",
            Description: "Sear raw meat in the pot. Cooking pot returns.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.RawMeatId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.CookingPotId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.RoastedMeatId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.CookingPotId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.2f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.6f,
            SortOrder: 57),

        new(
            Id: "combine-herbal-tea",
            Name: "Steep Herbal Tea",
            Description: "Herbs and spirit water — quenches thirst. Ladle optional soft quality later.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(FloraCatalog.HerbLeafId, 2),
                new CraftIngredient("spirit-water-flask", 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.HerbalTeaId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.15f,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.4f,
            SortOrder: 58),

        new(
            Id: "combine-trail-rations",
            Name: "Pack Trail Rations",
            Description: "Bread, meat, and tea into balanced rations. Cutting board returns.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.TrailBreadId, 1),
                new CraftIngredient(ResourceDropRules.RoastedMeatId, 1),
                new CraftIngredient(ResourceDropRules.HerbalTeaId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.CuttingBoardId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ResourceDropRules.TrailRationsId, 2),
                new CraftIngredient(ValleyCraftExpansionCatalog.CuttingBoardId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            StationSpeedBonus: 0.2f,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 3.2f,
            SortOrder: 59),

        new(
            Id: "combine-cooking-pot",
            Name: "Forge Cooking Pot",
            Description: "Hammer scrap into a kitchen pot for the cooking loop.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ScrapMetalId, 3),
                new CraftIngredient(ResourceDropRules.CutWoodId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.CookingPotId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.8f,
            SortOrder: 60),

        new(
            Id: "combine-wooden-ladle",
            Name: "Carve Wooden Ladle",
            Description: "Kitchen ladle from cut wood.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.WoodenLadleId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.0f,
            SortOrder: 61),

        new(
            Id: "combine-cutting-board",
            Name: "Plane Cutting Board",
            Description: "Hardwood prep board for trail rations.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 2)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.CuttingBoardId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.4f,
            SortOrder: 62),

        // --- Ranged / trapping / riding ---
        new(
            Id: "combine-hunting-bow",
            Name: "Craft Hunting Bow",
            Description: "Laminate wood and cordage into a hunting bow (Pierce / Bows).",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 3),
                new CraftIngredient("cordage", 2)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.HuntingBowId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 3.6f,
            SortOrder: 63),

        new(
            Id: "combine-light-crossbow",
            Name: "Assemble Light Crossbow",
            Description: "Stock and scrap into a light crossbow.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 2),
                new CraftIngredient(ScrapMetalId, 2),
                new CraftIngredient("cordage", 1)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.LightCrossbowId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 5f,
            DefaultCastSeconds: 4.2f,
            SortOrder: 64),

        new(
            Id: "combine-throwing-knife",
            Name: "Forge Throwing Knife",
            Description: "Balanced scrap blade for short-range Pierce throws.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ScrapMetalId, 1),
                new CraftIngredient("cordage", 1)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.ThrowingKnifeId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 2.8f,
            SortOrder: 65),

        new(
            Id: "combine-arrow-bundle",
            Name: "Fletch Arrow Bundle",
            Description: "Wood and fiber into spare shafts (ammo stock).",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 1),
                new CraftIngredient(ResourceDropRules.PlantFiberId, 2)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.WoodenArrowBundleId, 5)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.2f,
            SortOrder: 66),

        new(
            Id: "combine-snare-kit",
            Name: "Assemble Snare Kit",
            Description: "Cordage and pegs for Trapping snares.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient("cordage", 2),
                new CraftIngredient(FloraCatalog.WoodenPegsId, 2)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.SnareKitId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.4f,
            SortOrder: 67),

        new(
            Id: "combine-trap-cage",
            Name: "Weave Trap Cage",
            Description: "Fiber cage for small-game Trapping.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.CutWoodId, 2),
                new CraftIngredient(ResourceDropRules.PlantFiberId, 4)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.TrapCageId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 3.4f,
            SortOrder: 68),

        new(
            Id: "combine-simple-bridle",
            Name: "Braid Simple Bridle",
            Description: "Cordage bridle for Riding practice on livestock.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftWood,
            Inputs:
            [
                new CraftIngredient("cordage", 3)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.SimpleBridleId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 2.6f,
            SortOrder: 69),

        new(
            Id: "combine-riding-saddle",
            Name: "Stitch Riding Saddle",
            Description: "Hide and wood into a livestock saddle.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftCloth,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.AnimalHideId, 2),
                new CraftIngredient(ResourceDropRules.CutWoodId, 2),
                new CraftIngredient(ValleyCraftExpansionCatalog.SpoolOfThreadId, 2)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.RidingSaddleId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 4f,
            DefaultCastSeconds: 4.0f,
            SortOrder: 70),

        // --- Tailoring ---
        new(
            Id: "combine-spool-thread",
            Name: "Spin Thread",
            Description: "Twist plant fiber into sewing thread.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftCloth,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.PlantFiberId, 3)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.SpoolOfThreadId, 2)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.0f,
            SortOrder: 71),

        new(
            Id: "combine-cloth-scrap",
            Name: "Weave Cloth Scrap",
            Description: "Fiber into rough cloth for cloaks and padding.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftCloth,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.PlantFiberId, 4)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.ClothScrapId, 2)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.2f,
            SortOrder: 72),

        new(
            Id: "combine-bone-needle",
            Name: "Carve Bone Needle",
            Description: "Fine needle from scrap — Tailoring essential.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftCloth,
            Inputs:
            [
                new CraftIngredient(ScrapMetalId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.BoneNeedleId, 2)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.0f,
            SortOrder: 73),

        new(
            Id: "combine-tailor-shears",
            Name: "Forge Tailor Shears",
            Description: "Scrap shears for cloth and hide.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftMetal,
            Inputs:
            [
                new CraftIngredient(ScrapMetalId, 2)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.TailorShearsId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.0f,
            SortOrder: 74),

        new(
            Id: "combine-linen-cloak",
            Name: "Sew Linen Cloak",
            Description: "Cloth and thread into a light travel cloak.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftCloth,
            Inputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.ClothScrapId, 4),
                new CraftIngredient(ValleyCraftExpansionCatalog.SpoolOfThreadId, 2),
                new CraftIngredient(ValleyCraftExpansionCatalog.BoneNeedleId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.LinenCloakId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.BoneNeedleId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 3.6f,
            SortOrder: 75),

        new(
            Id: "combine-hide-vest",
            Name: "Stitch Hide Vest",
            Description: "Animal hide into a sturdy vest.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftCloth,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.AnimalHideId, 2),
                new CraftIngredient(ValleyCraftExpansionCatalog.SpoolOfThreadId, 2),
                new CraftIngredient(ValleyCraftExpansionCatalog.BoneNeedleId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.HideVestId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.BoneNeedleId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 3.8f,
            SortOrder: 76),

        new(
            Id: "combine-padded-jacket",
            Name: "Quilt Padded Jacket",
            Description: "Cloth and hide padding — Tailoring soft gate.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftCloth,
            Inputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.ClothScrapId, 3),
                new CraftIngredient(ResourceDropRules.AnimalHideId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.SpoolOfThreadId, 3),
                new CraftIngredient(ValleyCraftExpansionCatalog.BoneNeedleId, 1)
            ],
            Outputs:
            [
                new CraftIngredient(ValleyCraftExpansionCatalog.PaddedJacketId, 1),
                new CraftIngredient(ValleyCraftExpansionCatalog.BoneNeedleId, 1)
            ],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 5f,
            DefaultCastSeconds: 4.4f,
            SortOrder: 77),

        // --- Rune crafting (flat plate inscription; workbench preferred, hand OK) ---
        new(
            Id: "combine-blank-rune-plate",
            Name: "Cut Blank Rune Plate",
            Description: "Saw a thin slate for madra inscription.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftRune,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.RoughStoneId, 1),
                new CraftIngredient(ResourceDropRules.PlantFiberId, 1)
            ],
            Outputs: [new CraftIngredient(RuneCatalog.BlankRunePlateId, 1)],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.2f,
            SortOrder: 200),

        new(
            Id: "inscribe-rune-keep-away",
            Name: "Inscribe Keep-Away Sigil",
            Description: "Flow madra through the starter keep-away stroke onto a blank plate.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftRune,
            Inputs:
            [
                new CraftIngredient(RuneCatalog.BlankRunePlateId, 1)
            ],
            Outputs: [new CraftIngredient(RuneCatalog.InscribedKeepAwayId, 1)],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.5f,
            SortOrder: 201),

        new(
            Id: "inscribe-rune-straighten",
            Name: "Inscribe Straighten Mark",
            Description: "Hidden until you practice the straighten stroke on the Runes page.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftRune,
            Inputs:
            [
                new CraftIngredient(RuneCatalog.BlankRunePlateId, 1)
            ],
            Outputs: [new CraftIngredient(RuneCatalog.InscribedStraightenId, 1)],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 2f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 2.8f,
            SortOrder: 202),

        new(
            Id: "inscribe-rune-linking",
            Name: "Inscribe Linking Seal",
            Description: "Soulsmith clasp. Discover via Runes practice or a teacher.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftRune,
            Inputs:
            [
                new CraftIngredient(RuneCatalog.BlankRunePlateId, 1)
            ],
            Outputs: [new CraftIngredient(RuneCatalog.InscribedLinkingId, 1)],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 3f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 3.2f,
            SortOrder: 203),

        // --- Soulsmithing (forge; hidden discovery) ---
        new(
            Id: "soulforge-emberform-cleaver",
            Name: "Bind Emberform Cleaver",
            Description: "Link Fire Striker form + Fire gem + remnant matter with a Linking Rune.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftSoulsmith,
            Inputs:
            [
                new CraftIngredient(SoulsmithCatalog.FormFireStrikerId, 1),
                new CraftIngredient(SoulsmithCatalog.MadraGemFireId, 1),
                new CraftIngredient(SoulsmithCatalog.RemnantBoneId, 1),
                new CraftIngredient(SoulsmithCatalog.SpiritIronShardId, 1),
                new CraftIngredient(RuneCatalog.InscribedLinkingId, 1)
            ],
            Outputs: [new CraftIngredient(SoulsmithCatalog.EmberformCleaverId, 1)],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 3f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 5f,
            SortOrder: 210),

        new(
            Id: "soulforge-gale-step-boots",
            Name: "Bind Gale-Step Boots",
            Description: "Wind Enforcer form into boots — technique memory without personal weave.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftSoulsmith,
            Inputs:
            [
                new CraftIngredient(SoulsmithCatalog.FormWindEnforcerId, 1),
                new CraftIngredient(SoulsmithCatalog.MadraGemWindId, 1),
                new CraftIngredient(ResourceDropRules.AnimalHideId, 2),
                new CraftIngredient(RuneCatalog.InscribedLinkingId, 1)
            ],
            Outputs: [new CraftIngredient(SoulsmithCatalog.GaleStepBootsId, 1)],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 4f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 5.2f,
            SortOrder: 211),

        new(
            Id: "soulforge-stonebulwark-orb",
            Name: "Bind Stonebulwark Orb",
            Description: "Earth Forger form + Earth gem into a defensive soulseed.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftSoulsmith,
            Inputs:
            [
                new CraftIngredient(SoulsmithCatalog.FormEarthForgerId, 1),
                new CraftIngredient(SoulsmithCatalog.MadraGemEarthId, 1),
                new CraftIngredient(SoulsmithCatalog.SpiritIronShardId, 1),
                new CraftIngredient(RuneCatalog.InscribedLinkingId, 1)
            ],
            Outputs: [new CraftIngredient(SoulsmithCatalog.StonebulwarkShieldId, 1)],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 4f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 5.2f,
            SortOrder: 212),

        new(
            Id: "soulforge-iron-arm",
            Name: "Forge Iron Remnant Arm",
            Description: "Prosthetic arm for a quest-unlocked body slot. Improve later via soulsmithing.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftSoulsmith,
            Inputs:
            [
                new CraftIngredient(SoulsmithCatalog.SpiritIronShardId, 3),
                new CraftIngredient(SoulsmithCatalog.RemnantBoneId, 2),
                new CraftIngredient(SoulsmithCatalog.MadraGemPureId, 1),
                new CraftIngredient(RuneCatalog.InscribedLinkingId, 1)
            ],
            Outputs: [new CraftIngredient(SoulsmithCatalog.ProstheticIronArmId, 1)],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 5f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 6f,
            SortOrder: 220),

        new(
            Id: "soulforge-copper-eye",
            Name: "Forge Copper Sight Eye",
            Description: "Prosthetic eye for a quest-unlocked body slot.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftSoulsmith,
            Inputs:
            [
                new CraftIngredient(ScrapMetalId, 2),
                new CraftIngredient(SoulsmithCatalog.MadraGemPureId, 1),
                new CraftIngredient(RuneCatalog.InscribedLinkingId, 1)
            ],
            Outputs: [new CraftIngredient(SoulsmithCatalog.ProstheticCopperEyeId, 1)],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 5f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 5.5f,
            SortOrder: 221),

        new(
            Id: "soulforge-hound-core",
            Name: "Awaken Soulforged Hound Core",
            Description: "Construct companion core — Use to summon a hound that carries and attacks beside you.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftSoulsmith,
            Inputs:
            [
                new CraftIngredient(SoulsmithCatalog.RemnantBoneId, 2),
                new CraftIngredient(SoulsmithCatalog.SpiritIronShardId, 2),
                new CraftIngredient(SoulsmithCatalog.MadraGemFireId, 1),
                new CraftIngredient(RuneCatalog.InscribedLinkingId, 1),
                new CraftIngredient(ResourceDropRules.RawMeatId, 1)
            ],
            Outputs: [new CraftIngredient(SoulsmithCatalog.SoulforgedHoundCoreId, 1)],
            RequiredStationKind: CraftStationKinds.Forge,
            AllowsHandCraft: false,
            SoftGateSkillLevel: 4f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 5.5f,
            SortOrder: 230),

        new(
            Id: "combine-beast-treat",
            Name: "Wrap Beast Treat",
            Description: "Dried meat with a whisper of Life Madra — sacred beasts may accept this gift.",
            Kind: CraftRecipeKinds.Combine,
            SkillActionKind: SkillActionKinds.CraftFood,
            Inputs:
            [
                new CraftIngredient(ResourceDropRules.RawMeatId, 1),
                new CraftIngredient(FloraCatalog.HerbLeafId, 1)
            ],
            Outputs: [new CraftIngredient(SacredBeastCatalog.BeastTreatId, 1)],
            RequiredStationKind: CraftStationKinds.Workbench,
            AllowsHandCraft: true,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 1.8f,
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
