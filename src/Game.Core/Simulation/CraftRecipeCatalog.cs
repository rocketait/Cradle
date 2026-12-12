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
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 1.8f,
            SortOrder: 40),

        // Discovery-flagged sample — hidden until discovery plumbing lands.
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
            SoftGateSkillLevel: 15f,
            RequiresDiscovery: true,
            DefaultCastSeconds: 4f,
            SortOrder: 200)
    ];

    private static readonly Dictionary<string, CraftRecipeDefinition> ById =
        Recipes.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<CraftRecipeDefinition> AllRecipes => Recipes;

    public static CraftRecipeDefinition? GetRecipe(string? recipeId) =>
        !string.IsNullOrWhiteSpace(recipeId) && ById.TryGetValue(recipeId.Trim(), out var recipe)
            ? recipe
            : null;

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
        SkillCatalog.EnsurePlayerSkills(character);
        discoveredRecipeIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (recipe.RequiresDiscovery && !discoveredRecipeIds.Contains(recipe.Id))
        {
            return false;
        }

        var binding = SkillCatalog.GetActionBinding(recipe.SkillActionKind);
        if (binding is null)
        {
            return true;
        }

        var level = SkillRules.GetSkillValue(character, binding.PrimarySkillId);
        return level + 0.001f >= recipe.SoftGateSkillLevel;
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

    /// <summary>Legacy helper: skill/discovery only (no item filter).</summary>
    public static IReadOnlyList<CraftRecipeDefinition> GetVisibleRecipes(
        PlayerCharacter character,
        IReadOnlySet<string>? discoveredRecipeIds = null) =>
        GetSkillVisibleRecipes(character, discoveredRecipeIds);
}
