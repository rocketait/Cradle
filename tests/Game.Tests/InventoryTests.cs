using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class InventoryTests
{
    [Fact]
    public void Containers_EnforceBulkRoles_HandsEncumbrance_Availability_AndSoulspacePrivacy()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadWorldContainers(InventoryRules.BuildStarterWorldContainers("StartingValley_Center"));

        // 1. Foundation character: Soulspace is LOCKED until Copper stage!
        var foundation = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Unsouled",
            Stage = "Foundation",
            ZoneId = "StartingValley_Center",
            X = 2.5f,
            Y = 2.5f, // Standing right next to Valley Supply Chest at (2.5, 2.5)
            Z = 0f
        };
        engine.LoadPersonalContainers(foundation.Id, InventoryRules.BuildDefaultPersonalContainers(foundation.Id));
        engine.EnterWorld("conn-found", foundation);

        var invFound = engine.GetCharacterInventory("conn-found")!;
        var soulFound = Assert.Single(invFound.Containers, c => c.ContainerType == ContainerTypes.Soulspace);
        Assert.False(soulFound.IsAvailable);
        Assert.Contains("Copper", soulFound.UnavailableReason ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.True(soulFound.IsPrivate);
        Assert.False(soulFound.IsStealable);

        // 2. Bulk specialization:
        //    - Valley Supply Chest has a Huge Blackflame Brazier (Bulk 25, 45 kg) & Large Hewn Quarry Stone (Bulk 18, 28 kg)
        //    - Pockets (max bulk 2) & Backpack (max bulk 10) REJECT them; Hands (max bulk 30) ACCEPTS them!
        var chest = Assert.Single(invFound.Containers, c => c.ContainerType == ContainerTypes.WorldChest);
        var hands = Assert.Single(invFound.Containers, c => c.ContainerType == ContainerTypes.Hands);
        var pockets = Assert.Single(invFound.Containers, c => c.ContainerType == ContainerTypes.Pockets);
        var backpack = Assert.Single(invFound.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        Assert.True(chest.IsAvailable);

        var brazier = Assert.Single(chest.Items, i => i.ItemDefinitionId == "blackflame-brazier");

        // Reject into Pockets
        Assert.False(engine.TryTransferItem("conn-found", chest.ContainerId, brazier.ItemId, pockets.ContainerId, 1, out var pocketReject, out _));
        Assert.Contains("too large", pocketReject.Message, StringComparison.OrdinalIgnoreCase);

        // Reject into Backpack
        Assert.False(engine.TryTransferItem("conn-found", chest.ContainerId, brazier.ItemId, backpack.ContainerId, 1, out var packReject, out _));
        Assert.Contains("too large", packReject.Message, StringComparison.OrdinalIgnoreCase);

        // Accept into Hands -> triggers heavy-carry encumbrance (< 1.0x move speed)
        Assert.True(engine.TryTransferItem("conn-found", chest.ContainerId, brazier.ItemId, hands.ContainerId, 1, out var handOk, out _));
        Assert.True(handOk.Success);
        Assert.True(handOk.Inventory!.HandsEncumbranceMultiplier < 0.90f,
            $"Expected 45kg brazier in Hands to slow movement (got {handOk.Inventory.HandsEncumbranceMultiplier}).");

        // 3. Backpack Set Down -> temporarily unavailable until re-equipped!
        Assert.True(engine.TryToggleContainerEquip("conn-found", backpack.ContainerId, out var setDownRes, out _));
        var bpDown = Assert.Single(setDownRes.Inventory!.Containers, c => c.ContainerId == backpack.ContainerId);
        Assert.False(bpDown.IsAvailable);

        var scaleInPockets = Assert.Single(pockets.Items, i => i.ItemDefinitionId == "lowgrade-scale");
        Assert.False(engine.TryTransferItem("conn-found", pockets.ContainerId, scaleInPockets.ItemId, backpack.ContainerId, 1, out _, out _));

        // Re-equip Backpack -> available again!
        Assert.True(engine.TryToggleContainerEquip("conn-found", backpack.ContainerId, out var equipRes, out _));
        Assert.True(Assert.Single(equipRes.Inventory!.Containers, c => c.ContainerId == backpack.ContainerId).IsAvailable);

        // 4. Copper character: Soulspace unlocks, accepts Medium sword, and is 100% HIDDEN from other players' inspect!
        var copper = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperArtist",
            Stage = "Copper",
            CoreDensity = 110f,
            ZoneId = "StartingValley_Center",
            X = 2.5f,
            Y = 2.5f,
            Z = 0f
        };
        engine.LoadPersonalContainers(copper.Id, InventoryRules.BuildDefaultPersonalContainers(copper.Id));
        engine.EnterWorld("conn-copper", copper);

        var invCopper = engine.GetCharacterInventory("conn-copper")!;
        var copperSoul = Assert.Single(invCopper.Containers, c => c.ContainerType == ContainerTypes.Soulspace);
        var copperBp = Assert.Single(invCopper.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        Assert.True(copperSoul.IsAvailable);

        var sword = Assert.Single(copperBp.Items, i => i.ItemDefinitionId == "forged-iron-sword");
        Assert.True(engine.TryTransferItem("conn-copper", copperBp.ContainerId, sword.ItemId, copperSoul.ContainerId, 1, out var soulRes, out _));
        Assert.Single(Assert.Single(soulRes.Inventory!.Containers, c => c.ContainerId == copperSoul.ContainerId).Items);

        // Another player inspecting CopperArtist NEVER sees Soulspace!
        var publicView = engine.InspectPublicContainersForCharacter(copper.Id, foundation.Id);
        Assert.DoesNotContain(publicView, c => c.ContainerType == ContainerTypes.Soulspace);
        Assert.Contains(publicView, c => c.ContainerType == ContainerTypes.Hands);

        // Owner inspecting self DOES see Soulspace!
        var selfView = engine.InspectPublicContainersForCharacter(copper.Id, copper.Id);
        Assert.Contains(selfView, c => c.ContainerType == ContainerTypes.Soulspace);

        // Another player trying to steal from Copper's Soulspace is strictly rejected!
        var swordInSoul = Assert.Single(Assert.Single(soulRes.Inventory.Containers, c => c.ContainerId == copperSoul.ContainerId).Items);
        Assert.False(engine.TryTransferItem("conn-found", copperSoul.ContainerId, swordInSoul.ItemId, hands.ContainerId, 1, out _, out _));
    }

    [Fact]
    public void ConsumableUse_RestoresHealthAndMadra_AndPackAnimalFollowsOwner()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadWorldContainers(InventoryRules.BuildStarterWorldContainers("StartingValley_Center"));

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Traveler",
            Stage = "Copper",
            CoreDensity = 100f,
            Health = 60f,
            MaxHealth = 140f,
            MadraCurrent = 30f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = -2.0f,
            Y = -3.0f, // Standing right next to Valley Pack Mule at (-2.0, -3.0)
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-trav", player);

        // 1. Use Orus Fruit from Pockets -> restores Health (+25) and Madra (+20)!
        var inv = engine.GetCharacterInventory("conn-trav")!;
        var pockets = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Pockets);
        var fruit = Assert.Single(pockets.Items, i => i.ItemDefinitionId == "orus-fruit");
        var initialQty = fruit.Quantity;

        Assert.True(engine.TryUseItem("conn-trav", pockets.ContainerId, fruit.ItemId, out var useRes, out _));
        Assert.True(useRes.Success);
        engine.TryGetCharacterState("conn-trav", out var afterUse);
        Assert.True(afterUse!.Health >= 84.9f);
        Assert.True(afterUse.MadraCurrent >= 49.9f);
        var updatedFruit = Assert.Single(Assert.Single(useRes.Inventory!.Containers, c => c.ContainerId == pockets.ContainerId).Items, i => i.ItemDefinitionId == "orus-fruit");
        Assert.Equal(initialQty - 1, updatedFruit.Quantity);

        // 2. Hitch nearby Pack Mule and walk east -> Pack Mule follows owner smoothly!
        var mule = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.PackAnimal);
        Assert.True(mule.IsAvailable);
        Assert.True(engine.TryToggleContainerFollow("conn-trav", mule.ContainerId, out var hitchRes, out _));
        Assert.True(Assert.Single(hitchRes.Inventory!.Containers, c => c.ContainerId == mule.ContainerId).IsFollowing);

        engine.SetPlayerInput("conn-trav", new MovementInput(1f, 0f));
        for (var i = 0; i < 40; i++) engine.StepOnce(); // Walk 2 seconds east (~9 units)
        engine.SetPlayerInput("conn-trav", MovementInput.Zero);
        for (var i = 0; i < 40; i++) engine.StepOnce(); // Give mule 2 seconds to trot right up

        var snap = engine.BuildWorldSnapshotForConnection("conn-trav")!;
        var muleSnap = Assert.Single(snap.WorldContainers!, c => c.ContainerId == mule.ContainerId);
        Assert.True(muleSnap.X > 1.0f, $"Expected hitched Pack Mule to follow owner east from X=-2.0 (got X={muleSnap.X:F2}).");
        Assert.NotEmpty(engine.DrainDirtyContainers());
    }

    [Fact]
    public void DropAndPlace_CreatesGroundItem_RadiatesAura_AndPickupRestoresIt()
    {
        var map = new WorldMap();
        var auraField = new Game.Core.Spatial.VitalAuraField();
        var engine = new TickEngine(tickRatePerSecond: 20, auraField: auraField, worldMap: map);
        engine.LoadWorldContainers(InventoryRules.BuildStarterWorldContainers("StartingValley_Center"));

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Placer",
            Stage = "Copper",
            CoreDensity = 100f,
            ZoneId = "StartingValley_Center",
            X = 2.5f,
            Y = 2.5f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-place", player);

        // Grab the Ancient Sword Rack from the nearby chest into Hands.
        var inv = engine.GetCharacterInventory("conn-place")!;
        var chest = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.WorldChest);
        var hands = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Hands);
        var rack = Assert.Single(chest.Items, i => i.ItemDefinitionId == "ancient-sword-rack");
        Assert.True(engine.TryTransferItem("conn-place", chest.ContainerId, rack.ItemId, hands.ContainerId, 1, out var grabRes, out _));
        var rackInHands = Assert.Single(Assert.Single(grabRes.Inventory!.Containers, c => c.ContainerId == hands.ContainerId).Items);

        // Place it in the world -> GroundItem appears in snapshot and radiates Sword aura.
        Assert.True(engine.TryDropItem("conn-place", hands.ContainerId, rackInHands.ItemId, 1, out var dropRes, out var srcAfter, out var ground));
        Assert.True(dropRes.Success);
        Assert.NotNull(ground);
        Assert.Empty(srcAfter!.Items);

        var snap = engine.BuildWorldSnapshotForConnection("conn-place")!;
        var groundSnap = Assert.Single(snap.WorldContainers!, c => c.ContainerType == ContainerTypes.GroundItem);
        Assert.Equal("ancient-sword-rack", groundSnap.ItemDefinitionId);

        var aura = engine.SampleAuraAt("StartingValley_Center", ground!.X, ground.Y, 0f);
        Assert.Equal(AuraAspects.Sword, aura.Aspect);
        Assert.True(aura.Amount > 0f);

        // Pick it back up -> lands in Hands, ground prop and its aura disappear.
        Assert.True(engine.TryPickupGroundItem("conn-place", ground.Id, null, out var pickRes, out var dest, out var deleted));
        Assert.True(pickRes.Success);
        Assert.True(deleted);
        Assert.Equal(ContainerTypes.Hands, dest!.ContainerType);

        var snapAfter = engine.BuildWorldSnapshotForConnection("conn-place")!;
        Assert.DoesNotContain(snapAfter.WorldContainers ?? [], c => c.ContainerType == ContainerTypes.GroundItem);
        var auraAfter = engine.SampleAuraAt("StartingValley_Center", ground.X, ground.Y, 0f);
        Assert.Equal(0f, auraAfter.Amount);
    }

    [Fact]
    public void TransferFromGroundItem_IsRejected_AndPartialStackDropWorks()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Dropper",
            Stage = "Copper",
            CoreDensity = 100f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-drop", player);

        var inv = engine.GetCharacterInventory("conn-drop")!;
        var pockets = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Pockets);
        var fruit = Assert.Single(pockets.Items, i => i.ItemDefinitionId == "orus-fruit");
        Assert.True(fruit.Quantity >= 2);

        // Drop 1 of the stack -> leaves remainder in Pockets and creates a GroundItem with quantity 1.
        Assert.True(engine.TryDropItem("conn-drop", pockets.ContainerId, fruit.ItemId, 1, out var dropRes, out var srcAfter, out var ground));
        Assert.True(dropRes.Success);
        Assert.NotNull(ground);
        Assert.Equal(fruit.Quantity - 1, Assert.Single(srcAfter!.Items, i => i.ItemDefinitionId == "orus-fruit").Quantity);

        var groundItem = Assert.Single(ground!.Items);
        Assert.Equal(1, groundItem.Quantity);

        // TryTransferItem must reject GroundItem as source so callers use TryPickupGroundItem.
        Assert.False(engine.TryTransferItem("conn-drop", ground.Id, groundItem.Id, pockets.ContainerId, 1, out var badMove, out _));
        Assert.False(badMove.Success);

        // Picking up via TryPickupGroundItem restores the stack in Pockets and deletes the GroundItem.
        Assert.True(engine.TryPickupGroundItem("conn-drop", ground.Id, pockets.ContainerId, out var pickRes, out var destAfter, out var deleted));
        Assert.True(pickRes.Success);
        Assert.True(deleted);
        Assert.Equal(fruit.Quantity, Assert.Single(destAfter!.Items, i => i.ItemDefinitionId == "orus-fruit").Quantity);
    }

    [Fact]
    public void StackTransfer_AndFullStackDrop_HonorRequestedQuantity()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "StackMover",
            Stage = "Copper",
            CoreDensity = 100f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-stack", player);

        var inv = engine.GetCharacterInventory("conn-stack")!;
        var pockets = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Pockets);
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var scales = Assert.Single(pockets.Items, i => i.ItemDefinitionId == "lowgrade-scale");
        Assert.True(scales.Quantity >= 4);

        // Move a chosen partial quantity, leaving the rest in Pockets.
        Assert.True(engine.TryTransferItem("conn-stack", pockets.ContainerId, scales.ItemId, backpack.ContainerId, 3, out var moveRes, out _));
        Assert.True(moveRes.Success);
        Assert.Equal(scales.Quantity - 3, Assert.Single(
            Assert.Single(moveRes.Inventory!.Containers, c => c.ContainerId == pockets.ContainerId).Items,
            i => i.ItemDefinitionId == "lowgrade-scale").Quantity);
        Assert.Equal(3, Assert.Single(
            Assert.Single(moveRes.Inventory.Containers, c => c.ContainerId == backpack.ContainerId).Items,
            i => i.ItemDefinitionId == "lowgrade-scale").Quantity);

        var fruit = Assert.Single(pockets.Items, i => i.ItemDefinitionId == "orus-fruit");
        Assert.True(fruit.Quantity >= 2);

        // Drop the whole stack in one action so the UI can offer Drop All / Place All.
        Assert.True(engine.TryDropItem("conn-stack", pockets.ContainerId, fruit.ItemId, fruit.Quantity, out var dropRes, out var srcAfter, out var ground));
        Assert.True(dropRes.Success);
        Assert.NotNull(ground);
        Assert.DoesNotContain(srcAfter!.Items, i => i.ItemDefinitionId == "orus-fruit");
        Assert.Equal(fruit.Quantity, Assert.Single(ground!.Items).Quantity);

        Assert.True(engine.TryPickupGroundItem("conn-stack", ground.Id, pockets.ContainerId, out var pickRes, out var destAfter, out var deleted));
        Assert.True(pickRes.Success);
        Assert.True(deleted);
        Assert.Equal(fruit.Quantity, Assert.Single(destAfter!.Items, i => i.ItemDefinitionId == "orus-fruit").Quantity);
    }

    [Fact]
    public void WeaponAndToolActions_ExposeCatalogAndSculptTerrainAhead()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "ToolUser",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-tools", player);

        var inv = engine.GetCharacterInventory("conn-tools")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var sword = Assert.Single(backpack.Items, i => i.ItemDefinitionId == "forged-iron-sword");
        var shovel = Assert.Single(backpack.Items, i => i.ItemDefinitionId == "iron-shovel");

        Assert.Contains(sword.Actions, a => a.Id == "slash" && a.Kind == ItemActionKinds.Attack);
        Assert.Contains(shovel.Actions, a => a.Id == "dig" && a.Kind == ItemActionKinds.Dig);
        Assert.Contains(shovel.Actions, a => a.Id == "flatten" && a.Kind == ItemActionKinds.Flatten);

        // Abilities are locked while the gear sits in storage.
        Assert.False(engine.TryUseItemAction("conn-tools", backpack.ContainerId, sword.ItemId, "slash", out var lockedRes, out _, out _));
        Assert.Contains("Equip", lockedRes.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(engine.BuildWorldSnapshotForConnection("conn-tools")!.SelfCore!.EquippedActions ?? []);

        // Equipment cannot be filled by a plain transfer; it must go through Equip.
        var equipmentId = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Equipment).ContainerId;
        Assert.False(engine.TryTransferItem("conn-tools", backpack.ContainerId, sword.ItemId, equipmentId, 1, out _, out _));

        Assert.True(engine.TryEquipItem("conn-tools", backpack.ContainerId, sword.ItemId, out var equipSword, out var equipTouched));
        Assert.True(equipSword.Success);
        Assert.Contains(equipTouched, c => c.ContainerType == ContainerTypes.Equipment);
        var equipment = Assert.Single(equipSword.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var equippedSword = Assert.Single(equipment.Items, i => i.ItemDefinitionId == "forged-iron-sword");
        Assert.DoesNotContain(
            Assert.Single(equipSword.Inventory.Containers, c => c.ContainerType == ContainerTypes.Backpack).Items,
            i => i.ItemDefinitionId == "forged-iron-sword");

        var hotbarActions = engine.BuildWorldSnapshotForConnection("conn-tools")!.SelfCore!.EquippedActions!;
        Assert.Contains(hotbarActions, a => a.ActionId == "slash" && a.EquipSlot == EquipSlots.Weapon);
        Assert.DoesNotContain(hotbarActions, a => a.ActionId == "dig");

        Assert.True(engine.TryUseItemAction(
            "conn-tools",
            equipment.ContainerId,
            equippedSword.ItemId,
            "slash",
            out var slashRes,
            out var noUpsert,
            out var noRemoved));
        Assert.True(slashRes.Success);
        Assert.Contains("Slash", slashRes.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(noUpsert);
        Assert.Empty(noRemoved);
        var slashSnap = engine.BuildWorldSnapshotForConnection("conn-tools")!;
        Assert.Contains(
            slashSnap.ActiveEffects ?? [],
            fx => fx.Style == "Swing" && fx.OwnerCharacterId == player.Id && fx.Range > 0.5f);

        // Equipping the shovel swaps the sword (same Weapon slot) back into the Backpack.
        Assert.True(engine.TryEquipItem("conn-tools", backpack.ContainerId, shovel.ItemId, out var equipShovel, out _));
        Assert.Contains("returned", equipShovel.Message, StringComparison.OrdinalIgnoreCase);
        equipment = Assert.Single(equipShovel.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var equippedShovel = Assert.Single(equipment.Items);
        Assert.Equal("iron-shovel", equippedShovel.ItemDefinitionId);
        Assert.Contains(
            Assert.Single(equipShovel.Inventory.Containers, c => c.ContainerType == ContainerTypes.Backpack).Items,
            i => i.ItemDefinitionId == "forged-iron-sword");

        hotbarActions = engine.BuildWorldSnapshotForConnection("conn-tools")!.SelfCore!.EquippedActions!;
        Assert.Contains(hotbarActions, a => a.ActionId == "dig");
        Assert.DoesNotContain(hotbarActions, a => a.ActionId == "slash");

        // Cooldown blocks immediate re-use.
        Assert.False(engine.TryUseItemAction(
            "conn-tools",
            equipment.ContainerId,
            equippedShovel.ItemId,
            "dig",
            out var coolRes,
            out _,
            out _));
        Assert.Contains("recharging", coolRes.Message, StringComparison.OrdinalIgnoreCase);

        // Advance sim time past the sword cooldown so Dig can run.
        for (var i = 0; i < 20; i++)
        {
            engine.StepOnce();
        }

        // Face north so Dig targets a predictable vertex ahead of the player.
        engine.SetPlayerInput("conn-tools", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-tools", MovementInput.Zero);

        Assert.True(engine.TryUseItemAction(
            "conn-tools",
            equipment.ContainerId,
            equippedShovel.ItemId,
            "dig",
            out var digRes,
            out var upserted,
            out _));
        Assert.True(digRes.Success);
        Assert.Contains("Dig", digRes.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(upserted); // Dig now winds up on an action timer before sculpting.
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.Contains(
            engine.GetCharacterInventory("conn-tools")!.Containers.SelectMany(c => c.Items),
            i => i.ItemDefinitionId == ResourceDropRules.DirtId && i.Quantity >= 1);

        Assert.True(engine.TryUnequipItem("conn-tools", equippedShovel.ItemId, null, out var unequipRes, out _));
        Assert.True(unequipRes.Success);
        Assert.Empty(Assert.Single(unequipRes.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment).Items);
        Assert.Empty(engine.BuildWorldSnapshotForConnection("conn-tools")!.SelfCore!.EquippedActions ?? []);

        var pickaxeDef = Assert.Single(InventoryRules.BuildStarterItemDefinitions(), d => d.Id == "quarry-pickaxe");
        Assert.Contains(ItemActionCatalog.Parse(pickaxeDef.ActionsJson), a => a.Kind == ItemActionKinds.Mine);
        var spearDef = Assert.Single(InventoryRules.BuildStarterItemDefinitions(), d => d.Id == "iron-spear");
        Assert.Contains(ItemActionCatalog.Parse(spearDef.ActionsJson), a => a.Id == "thrust");
    }

    [Fact]
    public void ShovelDig_GrantsDirt_AndRaiseRequiresDirtInReach()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Digger",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-dirt", player);

        var inv = engine.GetCharacterInventory("conn-dirt")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var shovel = Assert.Single(backpack.Items, i => i.ItemDefinitionId == "iron-shovel");
        Assert.True(engine.TryEquipItem("conn-dirt", backpack.ContainerId, shovel.ItemId, out _, out _));
        var equipment = Assert.Single(engine.GetCharacterInventory("conn-dirt")!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var equipped = Assert.Single(equipment.Items);

        engine.SetPlayerInput("conn-dirt", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-dirt", MovementInput.Zero);

        Assert.True(engine.TryUseItemAction("conn-dirt", equipment.ContainerId, equipped.ItemId, "dig", out var dig, out _, out _));
        Assert.True(dig.Success, dig.Message);
        Assert.Contains("Dig", dig.Message, StringComparison.OrdinalIgnoreCase);
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.Contains(
            engine.GetCharacterInventory("conn-dirt")!.Containers.SelectMany(c => c.Items),
            i => i.ItemDefinitionId == ResourceDropRules.DirtId && i.Quantity >= 1);

        // Clear cooldown, then spend the dirt by Raising once so the next Raise has none left.
        for (var i = 0; i < 20; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryUseItemAction("conn-dirt", equipment.ContainerId, equipped.ItemId, "raise", out var raiseOk, out _, out _));
        Assert.True(raiseOk.Success, raiseOk.Message);
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.DoesNotContain(
            engine.GetCharacterInventory("conn-dirt")!.Containers.SelectMany(c => c.Items),
            i => i.ItemDefinitionId == ResourceDropRules.DirtId && i.Quantity > 0);

        for (var i = 0; i < 20; i++)
        {
            engine.StepOnce();
        }

        Assert.False(engine.TryUseItemAction("conn-dirt", equipment.ContainerId, equipped.ItemId, "raise", out var raiseFail, out _, out _));
        Assert.Contains("Dirt", raiseFail.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HammerBuild_SpendsStoneForStoneWall()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Builder",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-build", player);

        Assert.True(engine.TryGrantItemToCharacter(player.Id, ResourceDropRules.RoughStoneId, 2, null, out _, out _));

        var inv = engine.GetCharacterInventory("conn-build")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var hammer = Assert.Single(backpack.Items, i => i.ItemDefinitionId == ResourceDropRules.IronHammerId);
        Assert.Contains(hammer.Actions, a => a.Kind == ItemActionKinds.Build);
        Assert.True(engine.TryEquipItem("conn-build", backpack.ContainerId, hammer.ItemId, out _, out _));

        Assert.True(engine.TryPlayerBuildTile(
            "conn-build",
            0,
            1,
            0f,
            WorldTileTypes.StoneWall,
            out var built,
            out var tile,
            out _));
        Assert.True(built.Success, built.Message);
        Assert.Null(tile); // Build winds up on the action timer first.
        Assert.Contains("Building", built.Message, StringComparison.OrdinalIgnoreCase);
        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
        }

        var wall = map.GetTilesInRadius("StartingValley_Center", 0.5f, 1.5f, 0f, 0.2f, 0.2f)
            .SingleOrDefault(t => t.TileX == 0 && t.TileY == 1);
        Assert.NotNull(wall);
        Assert.Equal(WorldTileTypes.StoneWall, wall!.TileType);
        Assert.DoesNotContain(
            engine.GetCharacterInventory("conn-build")!.Containers.SelectMany(c => c.Items),
            i => i.ItemDefinitionId == ResourceDropRules.RoughStoneId);
    }

    [Fact]
    public void InventoryAccess_CountsAndSpendsWithoutKnowingContainers()
    {
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: new WorldMap());
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Accessor",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-access", player);

        Assert.True(engine.TryGrantItemToCharacter(player.Id, ResourceDropRules.DirtId, 3, null, out _, out _));
        Assert.Equal(3, engine.CountItemsInReach("conn-access", ResourceDropRules.DirtId));

        var spend = engine.TrySpendItemsInReach("conn-access", ResourceDropRules.DirtId, 2);
        Assert.True(spend.Success, spend.Message);
        Assert.Equal(1, engine.CountItemsInReach("conn-access", ResourceDropRules.DirtId));

        var deposit = engine.TryDepositItems(
            "conn-access",
            ResourceDropRules.RoughStoneId,
            1,
            dropX: 1f,
            dropY: 1f,
            dropZ: 0f);
        Assert.True(deposit.Success, deposit.Message);
        Assert.True(engine.CountItemsInReach("conn-access", ResourceDropRules.RoughStoneId) >= 1);
    }
}
