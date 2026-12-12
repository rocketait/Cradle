using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class WorldFieldEffectTests
{
    [Fact]
    public void Catalog_BurnAndPuddle_HaveCapsAndOppositeWaterRules()
    {
        Assert.True(WorldFieldEffectCatalog.Burn.MaxPerZone > 0);
        Assert.True(WorldFieldEffectCatalog.Puddle.MaxPerZone > 0);
        Assert.True(WorldFieldEffectCatalog.Burn.ExtinguishedByWater);
        Assert.False(WorldFieldEffectCatalog.Puddle.ExtinguishedByWater);
        Assert.True(WorldFieldEffectCatalog.Puddle.EvaporatePerSecond > 0f);
        Assert.True(WorldFieldEffectCatalog.CanPromoteToPersistent(WorldFieldKinds.Storm));
        Assert.False(WorldFieldEffectCatalog.CanPromoteToPersistent(WorldFieldKinds.Burn));
    }

    [Fact]
    public void Fire_IsResistedByStone_AndStrongVsWood()
    {
        var (stoneMult, stoneTag) = CombatRules.EvaluateElementalMultiplier(
            AuraAspects.Fire,
            DamageTargetMaterial.Stone);
        Assert.True(stoneMult < WorldFieldEffectCatalog.ResistQuenchThreshold);
        Assert.Equal("RESIST", stoneTag);

        var (woodMult, woodTag) = CombatRules.EvaluateElementalMultiplier(
            AuraAspects.Fire,
            DamageTargetMaterial.Wood);
        Assert.True(woodMult >= WorldFieldEffectCatalog.FuelMultiplierThreshold);
        Assert.Equal("WEAK!", woodTag);
    }

    [Fact]
    public void BurnField_DamagesCreatorStandingInIt()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SelfBurn",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            Health = 100f,
            MaxHealth = 100f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 120f,
            MadraMax = 120f,
            ResonanceSeed = 7
        };
        var core = caster.EnsureActiveCore();
        core.MadraCurrent = 120f;
        core.MadraMax = 120f;
        caster.SyncMirrorsFromActiveCore();
        caster.Techniques.Add(new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CharacterId = caster.Id,
            CoreId = core.Id,
            SlotIndex = 0,
            Name = "Dragon's Breath",
            TechniqueType = TechniqueTypes.Striker,
            Aspect = AuraAspects.Fire,
            MadraCost = 8f,
            StrainCost = 4f,
            PowerMultiplier = 1f,
            BindingMastery = 40f
        });

        engine.EnterWorld("conn-selfburn", caster);
        // Wood under the impact path so the burn is fueled instead of quenched by dirt.
        for (var y = 0; y <= 8; y++)
        {
            engine.SetWorldTile("StartingValley_Center", 0, y, 0f, WorldTileTypes.WoodFloor);
        }

        engine.SetPlayerInput("conn-selfburn", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-selfburn", MovementInput.Zero);

        Assert.True(engine.TryCastTechnique("conn-selfburn", caster.Techniques[0].Id, out _));

        var afterCast = engine.BuildWorldSnapshotForConnection("conn-selfburn");
        Assert.NotNull(afterCast?.WorldFields);
        var burn = Assert.Single(
            afterCast!.WorldFields!,
            f => string.Equals(f.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase));

        // Walk all the way into the striker impact burn (range ~6.5), then linger for pulses.
        engine.SetPlayerInput("conn-selfburn", new MovementInput(0f, 1f));
        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
            var me = engine.BuildWorldSnapshotForConnection("conn-selfburn")?
                .Entities.FirstOrDefault(e => e.CharacterId == caster.Id);
            if (me is null)
            {
                continue;
            }

            var dx = me.X - burn.X;
            var dy = me.Y - burn.Y;
            if (dx * dx + dy * dy <= burn.Radius * burn.Radius)
            {
                break;
            }
        }

        engine.SetPlayerInput("conn-selfburn", MovementInput.Zero);
        float SelfHealth() =>
            engine.BuildWorldSnapshotForConnection("conn-selfburn")?
                .Entities.FirstOrDefault(e => e.CharacterId == caster.Id)?.Health ?? 100f;

        var healthAtEntry = SelfHealth();
        for (var i = 0; i < 50; i++)
        {
            engine.StepOnce();
        }

        var snap = engine.BuildWorldSnapshotForConnection("conn-selfburn");
        Assert.NotNull(snap?.WorldFields);
        Assert.Contains(snap!.WorldFields!, f => string.Equals(f.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase));
        var healthAfter = SelfHealth();
        Assert.True(
            healthAfter < healthAtEntry - 0.5f,
            $"Expected self burn damage while standing in own field, health={healthAfter} (was {healthAtEntry})");
    }

    [Fact]
    public void BurnField_QuenchesFasterOnStoneThanWood()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "QuenchCaster",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 120f,
            MadraMax = 120f,
            ResonanceSeed = 11
        };
        var core = caster.EnsureActiveCore();
        core.MadraCurrent = 120f;
        core.MadraMax = 120f;
        caster.SyncMirrorsFromActiveCore();
        caster.Techniques.Add(new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CharacterId = caster.Id,
            CoreId = core.Id,
            SlotIndex = 0,
            Name = "Dragon's Breath",
            TechniqueType = TechniqueTypes.Striker,
            Aspect = AuraAspects.Fire,
            MadraCost = 8f,
            StrainCost = 4f,
            PowerMultiplier = 1f,
            BindingMastery = 40f
        });

        // Stone path — fire should resist-quench quickly.
        for (var y = 0; y <= 8; y++)
        {
            engine.SetWorldTile("StartingValley_Center", 0, y, 0f, WorldTileTypes.StoneFloor);
        }

        engine.EnterWorld("conn-stone", caster);
        engine.SetPlayerInput("conn-stone", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-stone", MovementInput.Zero);
        Assert.True(engine.TryCastTechnique("conn-stone", caster.Techniques[0].Id, out _));

        var stoneAliveTicks = 0;
        for (var i = 0; i < 400; i++)
        {
            engine.StepOnce();
            var snap = engine.BuildWorldSnapshotForConnection("conn-stone");
            if (snap?.WorldFields is null ||
                !snap.WorldFields.Any(f => string.Equals(f.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase)))
            {
                break;
            }

            stoneAliveTicks++;
        }

        engine.LeaveWorld("conn-stone", out _);

        // Wood path — fire should linger longer as fuel.
        var woodCaster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FuelCaster",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 120f,
            MadraMax = 120f,
            ResonanceSeed = 13
        };
        var woodCore = woodCaster.EnsureActiveCore();
        woodCore.MadraCurrent = 120f;
        woodCore.MadraMax = 120f;
        woodCaster.SyncMirrorsFromActiveCore();
        woodCaster.Techniques.Add(new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CharacterId = woodCaster.Id,
            CoreId = woodCore.Id,
            SlotIndex = 0,
            Name = "Dragon's Breath",
            TechniqueType = TechniqueTypes.Striker,
            Aspect = AuraAspects.Fire,
            MadraCost = 8f,
            StrainCost = 4f,
            PowerMultiplier = 1f,
            BindingMastery = 40f
        });

        var woodEngine = new TickEngine(tickRatePerSecond: 20);
        for (var y = 0; y <= 8; y++)
        {
            woodEngine.SetWorldTile("StartingValley_Center", 0, y, 0f, WorldTileTypes.WoodFloor);
        }

        woodEngine.EnterWorld("conn-wood", woodCaster);
        woodEngine.SetPlayerInput("conn-wood", new MovementInput(0f, 1f));
        woodEngine.StepOnce();
        woodEngine.SetPlayerInput("conn-wood", MovementInput.Zero);
        Assert.True(woodEngine.TryCastTechnique("conn-wood", woodCaster.Techniques[0].Id, out _));

        var woodAliveTicks = 0;
        for (var i = 0; i < 400; i++)
        {
            woodEngine.StepOnce();
            var snap = woodEngine.BuildWorldSnapshotForConnection("conn-wood");
            if (snap?.WorldFields is null ||
                !snap.WorldFields.Any(f => string.Equals(f.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase)))
            {
                break;
            }

            woodAliveTicks++;
        }

        Assert.True(stoneAliveTicks > 0, "Expected stone burn to live at least briefly.");
        Assert.True(
            woodAliveTicks > stoneAliveTicks + 20,
            $"Expected wood-fueled burn to outlast stone-quenched burn (wood={woodAliveTicks}, stone={stoneAliveTicks}).");
    }

    [Fact]
    public void WoodenBucketItems_AreSeededInStarterCatalog()
    {
        var defs = InventoryRules.BuildStarterItemDefinitions();
        var empty = Assert.Single(defs, d => d.Id == ResourceDropRules.WoodenBucketId);
        var filled = Assert.Single(defs, d => d.Id == ResourceDropRules.WoodenBucketWaterId);
        Assert.Equal(EquipSlots.Weapon, empty.EquipSlot);
        Assert.Equal(EquipSlots.Weapon, filled.EquipSlot);
        Assert.Contains(ItemActionCatalog.Parse(empty.ActionsJson), a => a.Kind == ItemActionKinds.GatherWater);
        Assert.Contains(ItemActionCatalog.Parse(filled.ActionsJson), a => a.Kind == ItemActionKinds.Douse);
    }

    [Fact]
    public void FireStriker_LeavesBurnField_AndWaterStriker_LeavesPuddle()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FieldCaster",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 120f,
            MadraMax = 120f,
            ResonanceSeed = 42
        };

        var core = caster.EnsureActiveCore();
        core.AspectCompositionJson = CoreAspectMix.Serialize(new Dictionary<string, float>
        {
            [AuraAspects.Fire] = 0.55f,
            [AuraAspects.Water] = 0.45f
        });
        core.MadraCurrent = 120f;
        core.MadraMax = 120f;
        caster.SyncMirrorsFromActiveCore();

        caster.Techniques.Add(new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CharacterId = caster.Id,
            CoreId = core.Id,
            SlotIndex = 0,
            Name = "Dragon's Breath",
            TechniqueType = TechniqueTypes.Striker,
            Aspect = AuraAspects.Fire,
            MadraCost = 8f,
            StrainCost = 4f,
            PowerMultiplier = 1f,
            BindingMastery = 40f
        });
        caster.Techniques.Add(new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CharacterId = caster.Id,
            CoreId = core.Id,
            SlotIndex = 1,
            Name = "Tidal Lance",
            TechniqueType = TechniqueTypes.Striker,
            Aspect = AuraAspects.Water,
            MadraCost = 8f,
            StrainCost = 4f,
            PowerMultiplier = 1f,
            BindingMastery = 40f
        });

        engine.EnterWorld("conn-field", caster);
        engine.SetPlayerInput("conn-field", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-field", MovementInput.Zero);

        var fireId = caster.Techniques[0].Id;
        Assert.True(engine.TryCastTechnique("conn-field", fireId, out var fireMsg));
        Assert.Contains("burn", fireMsg, StringComparison.OrdinalIgnoreCase);

        for (var i = 0; i < 25; i++)
        {
            engine.StepOnce();
        }

        var snap = engine.BuildWorldSnapshotForConnection("conn-field");
        Assert.NotNull(snap?.WorldFields);
        Assert.Contains(snap!.WorldFields!, f => string.Equals(f.Kind, WorldFieldKinds.Burn, StringComparison.OrdinalIgnoreCase));

        var waterId = caster.Techniques[1].Id;
        Assert.True(engine.TryCastTechnique("conn-field", waterId, out var waterMsg));
        Assert.Contains("puddle", waterMsg, StringComparison.OrdinalIgnoreCase);

        for (var i = 0; i < 5; i++)
        {
            engine.StepOnce();
        }

        snap = engine.BuildWorldSnapshotForConnection("conn-field");
        Assert.NotNull(snap?.WorldFields);
        Assert.Contains(snap!.WorldFields!, f => string.Equals(f.Kind, WorldFieldKinds.Puddle, StringComparison.OrdinalIgnoreCase));
    }
}
