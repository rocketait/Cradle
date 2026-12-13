using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class RuneSoulsmithCompanionTests
{
    [Fact]
    public void RuneCatalog_StarterKeepAway_IsKnown_AndPracticeDiscoversLinking()
    {
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Scribe",
            MadraCurrent = 100f,
            MadraMax = 100f
        };
        SkillCatalog.EnsurePlayerSkills(character);
        var linking = Assert.Single(RuneCatalog.All, r => r.Role == RuneCatalog.Roles.Linking);
        Assert.True(RuneCatalog.IsKnown(character, "rune-keep-away"));
        Assert.False(RuneCatalog.IsKnown(character, linking.Id));

        var engine = new TickEngine(tickRatePerSecond: 30);
        engine.EnterWorld("conn-rune", character);
        Assert.True(engine.TryPracticeRune(
            "conn-rune",
            linking.Id,
            linking.CanonicalPoints,
            out var msg,
            out var score,
            out var discovered), msg);
        Assert.True(score >= 55f);
        Assert.True(discovered);
        Assert.True(engine.TryGetCharacterState("conn-rune", out var after));
        Assert.True(RuneCatalog.IsKnown(after!, linking.Id));
        Assert.Contains("inscribe-rune-linking", CraftRecipeCatalog.GetDiscoveredRecipeIds(after!));
    }

    [Fact]
    public void SoulsmithRecipes_RequireDiscovery_AndHoundCore_AwakensCompanion()
    {
        Assert.Contains(CraftRecipeCatalog.AllRecipes, r => r.Id == "soulforge-hound-core" && r.RequiresDiscovery);
        Assert.Contains(CraftRecipeCatalog.AllRecipes, r => r.Id == "soulforge-emberform-cleaver");

        var engine = new TickEngine(tickRatePerSecond: 30);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Smith",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f
        };
        engine.EnterWorld("conn-hound", character);
        Assert.True(engine.TryGrantItemToCharacter(
            character.Id,
            SoulsmithCatalog.SoulforgedHoundCoreId,
            1,
            null,
            out _,
            out _));

        var inv = engine.GetCharacterInventory("conn-hound");
        Assert.NotNull(inv);
        var stack = inv!.Containers
            .SelectMany(c => c.Items.Select(i => (c.ContainerId, i)))
            .First(t => t.i.ItemDefinitionId == SoulsmithCatalog.SoulforgedHoundCoreId);

        Assert.True(engine.TryUseItem("conn-hound", stack.ContainerId, stack.i.ItemId, out var useResult, out _));
        Assert.True(useResult.Success, useResult.Message);

        var world = engine.BuildWorldSnapshotForConnection("conn-hound");
        Assert.NotNull(world?.WorldContainers);
        Assert.Contains(
            world!.WorldContainers!,
            c => c.HaulerProfile == HaulerMobilityProfiles.SoulConstructHound && c.IsFollowing);
    }

    [Fact]
    public void SacredWindFox_CanBeTamed_WithTreat_WhenNearDefeat()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Tamer",
            ZoneId = "StartingValley_Center",
            X = -6.5f,
            Y = 8.5f
        };
        engine.EnterWorld("conn-tame", character);
        Assert.True(engine.TryGrantItemToCharacter(
            character.Id, SacredBeastCatalog.BeastTreatId, 8, null, out _, out _));

        var snap = engine.BuildWorldSnapshotForConnection("conn-tame");
        var fox = Assert.Single(snap!.Npcs!, n => n.TemplateId == SacredBeastCatalog.WindFoxTemplate);
        var early = engine.OfferGiftToNpc("conn-tame", fox.NpcId, SacredBeastCatalog.BeastTreatId, 1);
        Assert.True(early.Success, early.Message);
        Assert.Contains("kindness", early.Message, StringComparison.OrdinalIgnoreCase);

        NpcInteractResult? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = engine.OfferGiftToNpc("conn-tame", fox.NpcId, SacredBeastCatalog.BeastTreatId, 1);
            if (last.Success && last.Message.Contains("Tamed", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
        }

        Assert.NotNull(last);
        Assert.True(last!.Success, last.Message);
        Assert.Contains("Tamed", last.Message, StringComparison.OrdinalIgnoreCase);

        var after = engine.BuildWorldSnapshotForConnection("conn-tame");
        Assert.Contains(
            after!.WorldContainers!,
            c => c.HaulerProfile == HaulerMobilityProfiles.TamedWindFox && c.IsFollowing);
    }

    [Fact]
    public void StoneLizard_CannotBeTamed()
    {
        var spec = SacredBeastCatalog.GetByTemplate(SacredBeastCatalog.StoneLizardTemplate)!;
        Assert.False(spec.CanBeTamed);
    }

    [Fact]
    public void ProstheticEquip_RequiresTeachUnlock()
    {
        var character = new PlayerCharacter { Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Name = "Hurt" };
        Assert.False(SoulsmithCatalog.HasProstheticSlotUnlocked(character, EquipSlots.ProstheticArm));
        Assert.True(SoulsmithCatalog.TryUnlockProstheticSlot(character, SoulsmithCatalog.UnlockProstheticArmTeachId));
        Assert.True(SoulsmithCatalog.HasProstheticSlotUnlocked(character, EquipSlots.ProstheticArm));
    }

    [Fact]
    public void StarterItemCatalog_IncludesRuneAndSoulsmithIds()
    {
        var ids = InventoryRules.BuildStarterItemDefinitions().Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains(RuneCatalog.BlankRunePlateId, ids);
        Assert.Contains(SoulsmithCatalog.SoulforgedHoundCoreId, ids);
        Assert.Contains(SacredBeastCatalog.BeastTreatId, ids);
        Assert.Contains(SoulsmithCatalog.EmberformCleaverId, ids);
    }
}
