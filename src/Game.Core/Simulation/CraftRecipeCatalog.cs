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
            Description: "Split Cut Wood into workable planks.",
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
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 2.2f,
            SortOrder: 10),

        new(
            Id: "combine-plank-bucket",
            Name: "Assemble Wooden Bucket",
            Description: "Bind planks with plant fiber into an empty wooden bucket.",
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
            SoftGateSkillLevel: 3f,
            DefaultCastSeconds: 3f,
            SortOrder: 20),

        new(
            Id: "combine-scrap-hammer",
            Name: "Forge Iron Hammer",
            Description: "Haft scrap metal onto a timber handle. Anywhere for now; forge station reserved later.",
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
            RequiredStationKind: CraftStationKinds.None,
            SoftGateSkillLevel: 1f,
            DefaultCastSeconds: 3.5f,
            SortOrder: 30),

        new(
            Id: "process-fiber-cordage",
            Name: "Twist Cordage",
            Description: "Spin plant fiber into durable cordage.",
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
            SoftGateSkillLevel: 2f,
            DefaultCastSeconds: 1.8f,
            SortOrder: 40),

        // Discovery-flagged sample — hidden until discovery plumbing lands; keeps the anti-wiki hook warm.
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
    /// Recipes visible in the Craft book: soft-gated by primary skill; discovery-flagged recipes omitted until known.
    /// </summary>
    public static IReadOnlyList<CraftRecipeDefinition> GetVisibleRecipes(
        PlayerCharacter character,
        IReadOnlySet<string>? discoveredRecipeIds = null)
    {
        ArgumentNullException.ThrowIfNull(character);
        SkillCatalog.EnsurePlayerSkills(character);
        discoveredRecipeIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var list = new List<CraftRecipeDefinition>();
        foreach (var recipe in Recipes.OrderBy(r => r.SortOrder).ThenBy(r => r.Name))
        {
            if (recipe.RequiresDiscovery
                && !discoveredRecipeIds.Contains(recipe.Id))
            {
                continue;
            }

            var binding = SkillCatalog.GetActionBinding(recipe.SkillActionKind);
            var skillId = binding?.PrimarySkillId;
            if (skillId is null)
            {
                list.Add(recipe);
                continue;
            }

            var level = SkillRules.GetSkillValue(character, skillId);
            if (level + 0.001f < recipe.SoftGateSkillLevel)
            {
                continue;
            }

            list.Add(recipe);
        }

        return list;
    }
}
