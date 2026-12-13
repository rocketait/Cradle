using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class NpcKillLootTablesTests
{
    [Fact]
    public void Vermin_AlwaysDropsRawMeat_AndOptionalExtrasAreDeterministic()
    {
        var rat = new NpcActor
        {
            Id = NpcCatalog.RatOneId,
            TemplateId = NpcCatalog.ValleyRatTemplate,
            Name = "Valley Rat",
            Role = NpcRoles.Vermin,
            ZoneId = "StartingValley_Center",
            Health = 1f,
            MaxHealth = 28f,
            IsHostile = true
        };

        var drops = NpcLootRules.GetKillDrops(rat);
        Assert.Contains(drops, d => d.ItemId == ResourceDropRules.RawMeatId && d.Quantity >= 1);

        // Same id → same extras every time.
        var again = NpcLootRules.GetKillDrops(rat);
        Assert.Equal(drops.Select(d => (d.ItemId, d.Quantity)), again.Select(d => (d.ItemId, d.Quantity)));
    }

    [Fact]
    public void Guard_DropsOneScale_CitizensDropNothing()
    {
        var guard = new NpcActor
        {
            Id = NpcCatalog.GuardShenId,
            TemplateId = NpcCatalog.GuardShenTemplate,
            Role = NpcRoles.Guard,
            ZoneId = "StartingValley_Center"
        };
        Assert.Equal(
            [new NpcLootRules.KillDrop(ShopCatalog.CurrencyItemId, 1)],
            NpcLootRules.GetKillDrops(guard));

        var mira = new NpcActor
        {
            Id = NpcCatalog.ElderMiraId,
            TemplateId = NpcCatalog.ElderMiraTemplate,
            Role = NpcRoles.Villager,
            ZoneId = "StartingValley_Center"
        };
        Assert.Empty(NpcLootRules.GetKillDrops(mira));
    }

    [Fact]
    public void KillingValleyRat_AutoLootsMeatAndToastsPickup()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "RatSlayer",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -7.2f,
            Z = -1f,
            Health = 100f,
            MaxHealth = 100f,
            Hunger = 100f,
            MaxHunger = 100f,
            Thirst = 100f,
            MaxThirst = 100f
        };
        engine.EnterWorld("conn-loot", character);

        // Stand next to RatOne (3.5, -7.5, -1) and face south.
        engine.SetPlayerInput(
            "conn-loot",
            new MovementInput(0f, 0f, FacingX: 0f, FacingY: -1f, HasFacing: true));

        Assert.True(engine.TryDepositItems("conn-loot", "forged-iron-sword", 1, 3.5f, -7.2f, -1f).Success);
        var inv = engine.GetCharacterInventory("conn-loot");
        Assert.NotNull(inv);
        Guid containerId = default;
        Guid itemId = default;
        foreach (var c in inv!.Containers)
        {
            var sword = c.Items.FirstOrDefault(i =>
                string.Equals(i.ItemDefinitionId, "forged-iron-sword", StringComparison.OrdinalIgnoreCase));
            if (sword is null)
            {
                continue;
            }

            containerId = c.ContainerId;
            itemId = sword.ItemId;
            break;
        }

        Assert.NotEqual(Guid.Empty, itemId);
        Assert.True(engine.TryEquipItem("conn-loot", containerId, itemId, out _, out _));

        var meatBefore = engine.CountItemsInReach("conn-loot", ResourceDropRules.RawMeatId);
        var ratBefore = engine.GetNpcSnapshots()
            .First(n => n.NpcId == NpcCatalog.RatOneId && n.IsAlive);
        Assert.True(ratBefore.Health > 0f);

        CelebrationNotice? lootToast = null;
        for (var i = 0; i < 40; i++)
        {
            engine.TryUseItemAction(
                "conn-loot",
                GetEquipmentContainerId(engine, "conn-loot"),
                GetEquippedSwordItemId(engine, "conn-loot"),
                "slash",
                out _,
                out _,
                out _);

            var snap = engine.BuildWorldSnapshotForConnection("conn-loot");
            if (snap?.SelfCore?.Celebrations is { Count: > 0 } notices)
            {
                lootToast ??= notices.FirstOrDefault(n =>
                    string.Equals(n.Kind, "LootPickup", StringComparison.OrdinalIgnoreCase));
            }

            var rat = engine.GetNpcSnapshots().First(n => n.NpcId == NpcCatalog.RatOneId);
            if (!rat.IsAlive || rat.Health <= 0.05f)
            {
                break;
            }
        }

        var ratAfter = engine.GetNpcSnapshots().First(n => n.NpcId == NpcCatalog.RatOneId);
        Assert.True(!ratAfter.IsAlive || ratAfter.Health <= 0.05f, "Expected the valley rat to die.");

        var meatAfter = engine.CountItemsInReach("conn-loot", ResourceDropRules.RawMeatId);
        Assert.True(meatAfter > meatBefore, $"Expected Raw Meat loot (before={meatBefore}, after={meatAfter}).");

        // Snapshot may have drained the toast on an earlier BuildWorldSnapshot — re-check via inventory path.
        // Prefer the captured toast; if a later drain ate it during the loop, kill another rat or assert meat alone.
        if (lootToast is null)
        {
            // Force one more snapshot in case toast was queued after last poll.
            var finalSnap = engine.BuildWorldSnapshotForConnection("conn-loot");
            lootToast = finalSnap?.SelfCore?.Celebrations?.FirstOrDefault(n =>
                string.Equals(n.Kind, "LootPickup", StringComparison.OrdinalIgnoreCase));
        }

        Assert.NotNull(lootToast);
        Assert.Equal("Picked up", lootToast!.Title);
        Assert.Contains("Raw Meat", lootToast.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DestroyingBush_AutoLootEmitsPickupToast()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Forager",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f,
            Health = 100f,
            MaxHealth = 100f,
            Hunger = 100f,
            MaxHunger = 100f,
            Thirst = 100f,
            MaxThirst = 100f
        };

        // Adjacent bush — lower HP than a full tree so one combat session finishes it.
        const int tx = 0;
        const int ty = 1;
        var groundZ = map.GetTerrainHeight("StartingValley_Center", tx + 0.5f, ty + 0.5f);
        var placeZ = WorldTileTypes.SnapZ(
            WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Bush, 0f, groundZ));
        var bush = engine.SetWorldTile("StartingValley_Center", tx, ty, placeZ, WorldTileTypes.Bush);
        Assert.NotNull(bush);

        // Soften durability so a few sword swings finish the harvest path.
        Assert.True(map.DamageTile("StartingValley_Center", tx, ty, placeZ, bush!.MaxHealth - 8f, out _, out var destroyedEarly));
        Assert.False(destroyedEarly);

        character.Z = map.GetTerrainHeight("StartingValley_Center", character.X, character.Y);
        engine.EnterWorld("conn-wood", character);
        engine.SetPlayerInput(
            "conn-wood",
            new MovementInput(0f, 0f, FacingX: 0f, FacingY: 1f, HasFacing: true));

        Assert.True(engine.TryDepositItems("conn-wood", "forged-iron-sword", 1, character.X, character.Y, character.Z).Success);
        EquipSword(engine, "conn-wood");

        var fiberBefore = engine.CountItemsInReach("conn-wood", ResourceDropRules.PlantFiberId);
        CelebrationNotice? lootToast = null;
        for (var i = 0; i < 30; i++)
        {
            engine.TryUseItemAction(
                "conn-wood",
                GetEquipmentContainerId(engine, "conn-wood"),
                GetEquippedSwordItemId(engine, "conn-wood"),
                "slash",
                out _,
                out _,
                out _);

            var snap = engine.BuildWorldSnapshotForConnection("conn-wood");
            if (snap?.SelfCore?.Celebrations is { Count: > 0 } notices)
            {
                lootToast ??= notices.FirstOrDefault(n =>
                    string.Equals(n.Kind, "LootPickup", StringComparison.OrdinalIgnoreCase));
            }

            if (map.GetTile("StartingValley_Center", tx, ty, placeZ) is null)
            {
                break;
            }
        }

        Assert.Null(map.GetTile("StartingValley_Center", tx, ty, placeZ));
        var fiberAfter = engine.CountItemsInReach("conn-wood", ResourceDropRules.PlantFiberId);
        Assert.True(fiberAfter > fiberBefore, $"Expected Plant Fiber (before={fiberBefore}, after={fiberAfter}).");
        Assert.NotNull(lootToast);
        Assert.Equal("Picked up", lootToast!.Title);
        Assert.Contains("Plant Fiber", lootToast.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static void EquipSword(TickEngine engine, string connectionId)
    {
        var inv = engine.GetCharacterInventory(connectionId);
        Assert.NotNull(inv);
        foreach (var c in inv!.Containers)
        {
            var sword = c.Items.FirstOrDefault(i =>
                string.Equals(i.ItemDefinitionId, "forged-iron-sword", StringComparison.OrdinalIgnoreCase));
            if (sword is null)
            {
                continue;
            }

            Assert.True(engine.TryEquipItem(connectionId, c.ContainerId, sword.ItemId, out _, out _));
            return;
        }

        Assert.Fail("Sword not found to equip.");
    }

    private static Guid GetEquipmentContainerId(TickEngine engine, string connectionId)
    {
        var inv = engine.GetCharacterInventory(connectionId);
        var equip = inv?.Containers.FirstOrDefault(c =>
            string.Equals(c.ContainerType, ContainerTypes.Equipment, StringComparison.OrdinalIgnoreCase));
        return equip?.ContainerId ?? Guid.Empty;
    }

    private static Guid GetEquippedSwordItemId(TickEngine engine, string connectionId)
    {
        var inv = engine.GetCharacterInventory(connectionId);
        var equip = inv?.Containers.FirstOrDefault(c =>
            string.Equals(c.ContainerType, ContainerTypes.Equipment, StringComparison.OrdinalIgnoreCase));
        var sword = equip?.Items.FirstOrDefault(i =>
            string.Equals(i.ItemDefinitionId, "forged-iron-sword", StringComparison.OrdinalIgnoreCase));
        return sword?.ItemId ?? Guid.Empty;
    }
}
