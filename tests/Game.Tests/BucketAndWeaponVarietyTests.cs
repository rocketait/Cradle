using Game.Core.Models;
using Game.Core.Simulation;
using Game.Core.Spatial;
using Xunit;

namespace Game.Tests;

public sealed class BucketAndWeaponVarietyTests
{
    [Fact]
    public void WoodenBucket_IsEquippableTool_WithGatherWaterAction()
    {
        var empty = Assert.Single(
            InventoryRules.BuildStarterItemDefinitions(),
            d => d.Id == ResourceDropRules.WoodenBucketId);
        Assert.Equal(EquipSlots.Weapon, empty.EquipSlot);
        Assert.Contains(
            ItemActionCatalog.Parse(empty.ActionsJson),
            a => a.Id == "gather-water" && a.Kind == ItemActionKinds.GatherWater);

        var filled = Assert.Single(
            InventoryRules.BuildStarterItemDefinitions(),
            d => d.Id == ResourceDropRules.WoodenBucketWaterId);
        Assert.Equal(EquipSlots.Weapon, filled.EquipSlot);
        Assert.Contains(
            ItemActionCatalog.Parse(filled.ActionsJson),
            a => a.Id == "douse" && a.Kind == ItemActionKinds.Douse);
    }

    [Fact]
    public void EquippedBucket_GathersWaterFromWaterAuraSpring()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());
        engine.LoadAuraSources(VitalAuraField.BuildStarterValleySources());

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BucketUser",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            // Azure Spirit Spring is at (-8, -10).
            X = -8f,
            Y = -10f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-bucket", player);

        var inv = engine.GetCharacterInventory("conn-bucket")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        // Starter backpack has no bucket — inject one.
        Assert.True(engine.TryGrantItemToCharacter(player.Id, ResourceDropRules.WoodenBucketId, 1, null, out _, out _));

        inv = engine.GetCharacterInventory("conn-bucket")!;
        backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var bucket = Assert.Single(backpack.Items, i => i.ItemDefinitionId == ResourceDropRules.WoodenBucketId);

        Assert.True(engine.TryEquipItem("conn-bucket", backpack.ContainerId, bucket.ItemId, out var equip, out _));
        Assert.True(equip.Success);
        var equipment = Assert.Single(equip.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var equipped = Assert.Single(equipment.Items);
        Assert.Equal(ResourceDropRules.WoodenBucketId, equipped.ItemDefinitionId);

        Assert.True(engine.TryUseItemAction(
            "conn-bucket",
            equipment.ContainerId,
            equipped.ItemId,
            "gather-water",
            out var fill,
            out _,
            out _));
        Assert.True(fill.Success);
        Assert.Contains("Azure Spirit Spring", fill.Message, StringComparison.OrdinalIgnoreCase);

        equipment = Assert.Single(fill.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var filled = Assert.Single(equipment.Items);
        Assert.Equal(ResourceDropRules.WoodenBucketWaterId, filled.ItemDefinitionId);
        Assert.Contains(
            engine.BuildWorldSnapshotForConnection("conn-bucket")!.SelfCore!.EquippedActions!,
            a => a.ActionId == "douse");
    }

    [Fact]
    public void WeaponCatalog_HasDistinctProfiles_AndCoherentRoughDps()
    {
        var defs = InventoryRules.BuildStarterItemDefinitions()
            .Where(d => d.Category == "Weapon")
            .ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

        Assert.Contains("iron-greatsword", defs.Keys);
        Assert.Contains("twin-iron-daggers", defs.Keys);
        Assert.Contains("iron-cleaver", defs.Keys);
        Assert.Contains("iron-mace", defs.Keys);
        Assert.Contains("iron-hatchet", defs.Keys);

        var sword = ItemActionCatalog.Parse(defs["forged-iron-sword"].ActionsJson).Single(a => a.Id == "slash");
        var great = ItemActionCatalog.Parse(defs["iron-greatsword"].ActionsJson).Single(a => a.Id == "smash");
        var stab = ItemActionCatalog.Parse(defs["twin-iron-daggers"].ActionsJson).Single(a => a.Id == "stab");
        var backstab = ItemActionCatalog.Parse(defs["twin-iron-daggers"].ActionsJson).Single(a => a.Id == "backstab");
        var cleave = ItemActionCatalog.Parse(defs["iron-cleaver"].ActionsJson).Single(a => a.Id == "cleave");
        var mace = ItemActionCatalog.Parse(defs["iron-mace"].ActionsJson).Single(a => a.Id == "crush");
        var hatchet = ItemActionCatalog.Parse(defs["iron-hatchet"].ActionsJson).Single(a => a.Id == "chop");

        Assert.True(great.Power > sword.Power);
        Assert.True(great.CooldownSeconds > sword.CooldownSeconds);
        Assert.Equal(ItemActionKinds.Attack, stab.Kind);
        Assert.Equal(ItemActionKinds.Backstab, backstab.Kind);
        Assert.True(stab.CooldownSeconds < sword.CooldownSeconds);
        Assert.True(backstab.BackstabMultiplier >= 1.5f);
        Assert.Equal(ItemActionKinds.Cleave, cleave.Kind);
        Assert.True(cleave.AreaRadius >= 1.2f);
        Assert.Equal(AuraAspects.Force, mace.Aspect);
        Assert.True(mace.Range < sword.Range);

        static float RoughDps(ItemActionSpec a) => a.Power / MathF.Max(0.15f, a.CooldownSeconds);

        var swordDps = RoughDps(sword);
        // Burst / reach / AoE / positional options should sit near baseline, not blow past it.
        Assert.InRange(RoughDps(great), swordDps * 0.7f, swordDps * 1.05f);
        Assert.InRange(RoughDps(stab), swordDps * 0.85f, swordDps * 1.15f);
        Assert.InRange(RoughDps(hatchet), swordDps * 0.85f, swordDps * 1.15f);
        Assert.True(RoughDps(cleave) < swordDps * 0.7f, "Cleave pays for AoE with lower single-target DPS.");
        Assert.True(RoughDps(backstab) * backstab.BackstabMultiplier > swordDps);
    }

    [Fact]
    public void Backstab_RequiresBeingBehindTarget()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var attacker = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Assassin",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            Health = 100f,
            MaxHealth = 100f
        };
        var victim = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Mark",
            Stage = "Copper",
            CoreDensity = 100f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 1.1f,
            Z = 0f,
            Health = 100f,
            MaxHealth = 100f
        };

        engine.LoadPersonalContainers(attacker.Id, InventoryRules.BuildDefaultPersonalContainers(attacker.Id));
        engine.LoadPersonalContainers(victim.Id, InventoryRules.BuildDefaultPersonalContainers(victim.Id));
        engine.EnterWorld("conn-atk", attacker);
        engine.EnterWorld("conn-vic", victim);

        // Face each other: attacker looks north, victim looks south (toward attacker) → not a backstab.
        engine.SetPlayerInput("conn-atk", new MovementInput(0f, 1f));
        engine.SetPlayerInput("conn-vic", new MovementInput(0f, -1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-atk", MovementInput.Zero);
        engine.SetPlayerInput("conn-vic", MovementInput.Zero);

        Assert.True(engine.TryGrantItemToCharacter(attacker.Id, "twin-iron-daggers", 1, null, out _, out _));
        var inv = engine.GetCharacterInventory("conn-atk")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var daggers = Assert.Single(backpack.Items, i => i.ItemDefinitionId == "twin-iron-daggers");
        Assert.True(engine.TryEquipItem("conn-atk", backpack.ContainerId, daggers.ItemId, out var equip, out _));
        var equipment = Assert.Single(equip.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var equipped = Assert.Single(equipment.Items);

        Assert.False(engine.TryUseItemAction(
            "conn-atk",
            equipment.ContainerId,
            equipped.ItemId,
            "backstab",
            out var fail,
            out _,
            out _));
        Assert.Contains("back", fail.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(engine.TryGetCharacterState("conn-vic", out var untouched));
        Assert.Equal(untouched!.MaxHealth, untouched.Health);

        // Turn victim to face north as well — attacker is now behind them.
        engine.SetPlayerInput("conn-vic", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-vic", MovementInput.Zero);

        for (var i = 0; i < 20; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryUseItemAction(
            "conn-atk",
            equipment.ContainerId,
            equipped.ItemId,
            "backstab",
            out var hit,
            out _,
            out _));
        Assert.True(hit.Success);
        Assert.Contains("behind", hit.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(engine.TryGetCharacterState("conn-vic", out var damagedVictim));
        Assert.True(damagedVictim!.Health < damagedVictim.MaxHealth);
    }

    [Fact]
    public void CleaverCleave_DamagesNearbyPlayersInArc()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var attacker = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Cleaver",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            Health = 100f,
            MaxHealth = 100f
        };
        var left = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Left",
            Stage = "Copper",
            CoreDensity = 100f,
            ZoneId = "StartingValley_Center",
            X = -0.8f,
            Y = 1.0f,
            Z = 0f,
            Health = 100f,
            MaxHealth = 100f
        };
        var right = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Right",
            Stage = "Copper",
            CoreDensity = 100f,
            ZoneId = "StartingValley_Center",
            X = 0.8f,
            Y = 1.0f,
            Z = 0f,
            Health = 100f,
            MaxHealth = 100f
        };

        engine.LoadPersonalContainers(attacker.Id, InventoryRules.BuildDefaultPersonalContainers(attacker.Id));
        engine.LoadPersonalContainers(left.Id, InventoryRules.BuildDefaultPersonalContainers(left.Id));
        engine.LoadPersonalContainers(right.Id, InventoryRules.BuildDefaultPersonalContainers(right.Id));
        engine.EnterWorld("conn-cleave", attacker);
        engine.EnterWorld("conn-left", left);
        engine.EnterWorld("conn-right", right);

        engine.SetPlayerInput("conn-cleave", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-cleave", MovementInput.Zero);

        Assert.True(engine.TryGrantItemToCharacter(attacker.Id, "iron-cleaver", 1, null, out _, out _));
        var inv = engine.GetCharacterInventory("conn-cleave")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var cleaver = Assert.Single(backpack.Items, i => i.ItemDefinitionId == "iron-cleaver");
        Assert.True(engine.TryEquipItem("conn-cleave", backpack.ContainerId, cleaver.ItemId, out var equip, out _));
        var equipment = Assert.Single(equip.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var equipped = Assert.Single(equipment.Items);

        Assert.True(engine.TryUseItemAction(
            "conn-cleave",
            equipment.ContainerId,
            equipped.ItemId,
            "cleave",
            out var res,
            out _,
            out _));
        Assert.True(res.Success);
        Assert.True(engine.TryGetCharacterState("conn-left", out var leftState));
        Assert.True(engine.TryGetCharacterState("conn-right", out var rightState));
        Assert.True(leftState!.Health < leftState.MaxHealth);
        Assert.True(rightState!.Health < rightState.MaxHealth);
    }

    [Fact]
    public void WeaponCraftRecipes_ArePresent()
    {
        var ids = CraftRecipeCatalog.AllRecipes.Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("combine-scrap-hatchet", ids);
        Assert.Contains("combine-scrap-mace", ids);
        Assert.Contains("combine-scrap-daggers", ids);
        Assert.Contains("combine-scrap-greatsword", ids);
        Assert.Contains("combine-hafted-cleaver", ids);

        var cleaver = Assert.Single(CraftRecipeCatalog.AllRecipes, r => r.Id == "combine-hafted-cleaver");
        Assert.True(cleaver.RequiresDiscovery);
        Assert.Equal(CraftStationKinds.Forge, CraftStationKinds.Normalize(cleaver.RequiredStationKind));
    }
}
