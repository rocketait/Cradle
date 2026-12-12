using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class CraftRecipeCatalogTests
{
    [Fact]
    public void Catalog_ExcludesCondensedStone_AndBindsCraftSkills()
    {
        Assert.Contains(SkillCatalog.AllDefinitions, d => d.Id == SkillCatalog.Ids.Blacksmithing);
        Assert.Equal(SkillCatalog.Ids.Mining, SkillCatalog.GetParentId(SkillCatalog.Ids.Blacksmithing));

        Assert.Equal(SkillCatalog.Ids.Carpentry, SkillCatalog.GetActionBinding(SkillActionKinds.ProcessWood)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Blacksmithing, SkillCatalog.GetActionBinding(SkillActionKinds.CraftMetal)!.PrimarySkillId);

        foreach (var recipe in CraftRecipeCatalog.AllRecipes)
        {
            Assert.DoesNotContain(
                recipe.Inputs,
                i => string.Equals(i.ItemDefinitionId, ResourceDropRules.CondensedStoneId, StringComparison.OrdinalIgnoreCase));
            Assert.True(CraftRecipeKinds.IsKnown(recipe.Kind));
        }
    }

    [Fact]
    public void VisibleRecipes_SoftGate_AndHideDiscovery()
    {
        var character = new PlayerCharacter { Id = Guid.NewGuid(), Name = "Crafter" };
        SkillCatalog.EnsurePlayerSkills(character);

        var visibleAtOne = CraftRecipeCatalog.GetVisibleRecipes(character);
        Assert.Contains(visibleAtOne, r => r.Id == "process-cut-wood-planks");
        Assert.DoesNotContain(visibleAtOne, r => r.Id == "combine-plank-bucket"); // soft gate 3
        Assert.DoesNotContain(visibleAtOne, r => r.RequiresDiscovery);

        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 5f;
        var afterCarpentry = CraftRecipeCatalog.GetVisibleRecipes(character);
        Assert.Contains(afterCarpentry, r => r.Id == "combine-plank-bucket");
        Assert.DoesNotContain(afterCarpentry, r => r.Id == "combine-fine-haft");

        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 15f;
        var discovered = CraftRecipeCatalog.GetVisibleRecipes(
            character,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "combine-fine-haft" });
        Assert.Contains(discovered, r => r.Id == "combine-fine-haft");
    }

    [Fact]
    public void StarterItemDefs_IncludeCraftMaterials()
    {
        var ids = InventoryRules.BuildStarterItemDefinitions().Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains(CraftRecipeCatalog.WoodPlankId, ids);
        Assert.Contains(CraftRecipeCatalog.ScrapMetalId, ids);
        Assert.Contains("cordage", ids);
        Assert.Contains("weapon-haft", ids);
    }
}
