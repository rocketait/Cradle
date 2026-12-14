using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class WorldMapTests
{
    [Fact]
    public void WorldMap_BlocksSolidWalls_AndAllowsSmoothDiagonalSliding()
    {
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 2, 0, 0f, WorldTileTypes.StoneWall);

        // Walking straight east into the wall at X=2 stops before penetrating the wall (PlayerRadius = 0.28)
        float x = 1.5f, y = 0.5f, z = 0f;
        for (var i = 0; i < 30; i++)
        {
            (x, y, z) = map.ResolveMovement("StartingValley_Center", x, y, z, x + 0.1f, y);
        }
        Assert.True(x <= 2.0f - WorldMap.PlayerRadius + 0.06f, $"Expected player to stop at wall edge (x={x:F2}).");
        Assert.Equal(0f, z);

        // Walking diagonally northeast slides smoothly north along the wall face without snagging!
        var startY = y;
        for (var i = 0; i < 15; i++)
        {
            (x, y, z) = map.ResolveMovement("StartingValley_Center", x, y, z, x + 0.08f, y - 0.08f);
        }
        Assert.True(y < startY - 0.8f, $"Expected smooth sliding along Y (startY={startY:F2}, endY={y:F2}).");
    }

    [Fact]
    public void WorldMap_ClimbsStairsSmoothlyToUpperLevels_DescendsIntoCellar_AndPreventsLedgeFalls()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // 1. Climb StairsNorth at (10, -5, Z=0.0) from Z=0.0 -> Z=1.0 seamlessly just by walking North!
        var climber = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "StairClimber",
            ZoneId = "StartingValley_Center",
            X = 10.5f,
            Y = -3.6f,
            Z = 0f
        };
        engine.EnterWorld("conn-climb", climber);
        engine.SetPlayerInput("conn-climb", new MovementInput(0f, -1f));

        bool sawMidRamp = false;
        for (var i = 0; i < 45; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-climb", out var st);
            if (st!.Z > 0.25f && st.Z < 0.75f)
            {
                sawMidRamp = true;
            }
            if (st.Y <= -5.4f)
            {
                break;
            }
        }

        engine.TryGetCharacterState("conn-climb", out var atSecondLevel);
        Assert.True(sawMidRamp, "Expected Z to climb continuously along the stair ramp.");
        Assert.Equal(1.0f, atSecondLevel!.Z, 2);

        // 2. Try walking straight south off an un-railed ledge or railing on Z=1.0 -> should stay safely at Z=1.0!
        var ledgeTester = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BalconyWalker",
            ZoneId = "StartingValley_Center",
            X = 7.5f,
            Y = -2.6f,
            Z = 1.0f
        };
        engine.EnterWorld("conn-ledge", ledgeTester);
        engine.SetPlayerInput("conn-ledge", new MovementInput(0f, 1f));
        for (var i = 0; i < 40; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-ledge", out var afterLedge);
        Assert.Equal(1.0f, afterLedge!.Z, 2);
        Assert.True(afterLedge.Y < -1.9f, "Expected balcony railing/ledge drop-off to prevent falling off Z=1.0.");

        // 3. Descend StairsEast at (5, -7, Z=-1.0) by walking West from (6.5, -6.5, Z=0.0) into the cellar at Z=-1.0!
        var cellarExplorer = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CellarExplorer",
            ZoneId = "StartingValley_Center",
            X = 6.4f,
            Y = -6.5f,
            Z = 0f
        };
        engine.EnterWorld("conn-cellar", cellarExplorer);
        engine.SetPlayerInput("conn-cellar", new MovementInput(-1f, 0f));
        for (var i = 0; i < 45; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-cellar", out var st);
            if (st!.X <= 4.5f) break;
        }
        engine.TryGetCharacterState("conn-cellar", out var inCellar);
        Assert.Equal(-1.0f, inCellar!.Z, 2);
    }

    [Fact]
    public void WorldMap_ClipsStrikerRaysAtSolidWalls_PassesOverRailings_AndSupportsLiveAdminTileEdits()
    {
        var engine = new TickEngine(tickRatePerSecond: 30, worldMap: new WorldMap());
        engine.SetWorldTile("StartingValley_Center", 3, 0, 0f, WorldTileTypes.StoneWall);
        engine.SetWorldTile("StartingValley_Center", 0, 3, 0f, WorldTileTypes.Railing);

        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "RayTester",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 100f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f
        };
        engine.EnterWorld("conn-ray", caster);

        // Face East toward StoneWall at X=3 -> Striker range should clip near ~2.6 units instead of full 6+ units!
        engine.SetPlayerInput("conn-ray", new MovementInput(1f, 0f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-ray", MovementInput.Zero);
        Assert.True(engine.TryCastStriker("conn-ray", out var wallShot, out _));
        Assert.NotNull(wallShot);
        Assert.True(wallShot!.Range < 3.2f, $"Expected StoneWall to clip Striker beam (range={wallShot.Range:F2}).");

        // Wait cooldown, then face South toward Railing at Y=3 -> Striker beam flies right over the railing!
        for (var i = 0; i < 25; i++) engine.StepOnce();
        engine.SetPlayerInput("conn-ray", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-ray", MovementInput.Zero);
        Assert.True(engine.TryCastStriker("conn-ray", out var railingShot, out _));
        Assert.NotNull(railingShot);
        Assert.True(railingShot!.Range > 4.5f, $"Expected Striker beam to pass over Railing (range={railingShot.Range:F2}).");

        // Verify WorldTiles snapshot reflects live SetWorldTile additions & erasures (global XY).
        var center = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.Center);
        var wallGX = center.ToGlobalTileX(3);
        var wallGY = center.ToGlobalTileY(0);
        var snap = engine.BuildWorldSnapshotForConnection("conn-ray")!;
        Assert.NotNull(snap.WorldTiles);
        Assert.Contains(snap.WorldTiles!, t => t.TileX == wallGX && t.TileY == wallGY && t.TileType == WorldTileTypes.StoneWall);

        engine.SetWorldTile("StartingValley_Center", 3, 0, 0f, WorldTileTypes.Empty);
        var snapAfterErase = engine.BuildWorldSnapshotForConnection("conn-ray")!;
        Assert.DoesNotContain(snapAfterErase.WorldTiles!, t => t.TileX == wallGX && t.TileY == wallGY);
    }

    [Fact]
    public void VitalAuraField_SupportsIndependent3DElevationLayers_AndAdminZSpawning()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Starter Sacred Valley Pavilion landmarks have distinct Vital Aura per vertical floor:
        // Cellar (Z = -1) -> Earth, 2nd Floor Pavilion (Z = +1) -> Sword, Watchtower Roof (Z = +2) -> Wind.
        var cellarAura = engine.SampleAuraAt("StartingValley_Center", 3f, -7f, -1f);
        var secondFloorAura = engine.SampleAuraAt("StartingValley_Center", 7f, -5f, 1f);
        var watchtowerAura = engine.SampleAuraAt("StartingValley_Center", 4.5f, -7.5f, 2f);

        Assert.Equal(AuraAspects.Earth, cellarAura.Aspect);
        Assert.True(cellarAura.Amount > 500f);

        Assert.Equal(AuraAspects.Sword, secondFloorAura.Aspect);
        Assert.True(secondFloorAura.Amount > 500f);

        Assert.Equal(AuraAspects.Wind, watchtowerAura.Aspect);
        Assert.True(watchtowerAura.Amount > 500f);

        // Admin-spawning Fire aura on the 2nd floor (Z = +1) at (20, 20) does NOT overwrite the ground floor (Z = 0) below it!
        var beforeGround = engine.SampleAuraAt("StartingValley_Center", 20f, 20f, 0f);
        var spawn = engine.SpawnAdminAuraField(
            "StartingValley_Center",
            x: 20f,
            y: 20f,
            aspect: AuraAspects.Fire,
            radius: 4f,
            amountPerCell: 1200f,
            density: 2.0f,
            secondaryAspect: null,
            secondaryRatio: 0f,
            z: 1f);

        Assert.Equal(1f, spawn.Z);
        var upperSpawned = engine.SampleAuraAt("StartingValley_Center", 20f, 20f, 1f);
        var afterGround = engine.SampleAuraAt("StartingValley_Center", 20f, 20f, 0f);

        Assert.Equal(AuraAspects.Fire, upperSpawned.Aspect);
        Assert.Equal(1200f, upperSpawned.Amount, 1);
        Assert.Equal(beforeGround.Aspect, afterGround.Aspect);
        Assert.Equal(beforeGround.Amount, afterGround.Amount, 1);
    }

    [Fact]
    public void RollingHills_FollowsSmoothHeightmap_AllowsAdminSculpting_AndBlocksSteepCliffs()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // 1. Central Sacred Valley clearing stays flat at Z = 0.0 for the Pavilion & Origin.
        Assert.Equal(0f, engine.SampleTerrainHeight("StartingValley_Center", 0f, 0f), 3);
        Assert.Equal(0f, engine.SampleTerrainHeight("StartingValley_Center", 6f, -5f), 3);

        // 2. Walking diagonally out into the rolling hills smoothly changes continuous Z elevation!
        var hiker = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "HillWalker",
            ZoneId = "StartingValley_Center",
            X = 14f,
            Y = 8f,
            Z = engine.SampleTerrainHeight("StartingValley_Center", 14f, 8f)
        };
        engine.EnterWorld("conn-hiker", hiker);
        engine.SetPlayerInput("conn-hiker", new MovementInput(1f, 1f));

        float minZ = hiker.Z;
        float maxZ = hiker.Z;
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-hiker", out var st);
            minZ = MathF.Min(minZ, st!.Z);
            maxZ = MathF.Max(maxZ, st.Z);
        }
        Assert.True(maxZ - minZ > 0.15f, $"Expected rolling hills to smoothly vary Z while walking (min={minZ:F2}, max={maxZ:F2}).");

        // 3. Admin Terrain Sculpting: Raise, Flatten, and Reset propagate cleanly into WorldStateSnapshot!
        var (raised, _) = engine.SculptTerrain("StartingValley_Center", 0, 2, TerrainSculptModes.Raise, 0f);
        Assert.NotEmpty(raised);
        Assert.Equal(0.25f, engine.SampleTerrainHeight("StartingValley_Center", 0f, 2f), 2);

        var (flattened, _) = engine.SculptTerrain("StartingValley_Center", 0, 2, TerrainSculptModes.Flatten, 1.0f);
        Assert.Equal(9, flattened.Count);
        Assert.Equal(1.0f, engine.SampleTerrainHeight("StartingValley_Center", 0f, 2f), 2);

        var (_, removed) = engine.SculptTerrain("StartingValley_Center", 0, 2, TerrainSculptModes.Reset, 0f);
        Assert.Equal(9, removed.Count);
        Assert.Equal(0f, engine.SampleTerrainHeight("StartingValley_Center", 0f, 2f), 2);

        // 4. Steep sculpted cliff (>= 1.5 Z jump across 1 tile) naturally blocks walking straight up!
        var map = new WorldMap();
        map.SetTerrainVertex("StartingValley_Center", 4, 0, 2.0f);
        map.SetTerrainVertex("StartingValley_Center", 4, 1, 2.0f);
        float px = 2.5f, py = 0.5f, pz = 0f;
        for (var i = 0; i < 30; i++)
        {
            (px, py, pz) = map.ResolveMovement("StartingValley_Center", px, py, pz, px + 0.1f, py);
        }
        Assert.True(px < 3.15f, $"Expected steep sculpted cliff to block movement (px={px:F2}, pz={pz:F2}).");
    }

    [Fact]
    public void VitalAuraField_HasZeroHardcodedWorldAura_AndRespondsDynamicallyToSqlOrPropSources()
    {
        var field = new Game.Core.Spatial.VitalAuraField();

        // Brand-new field with no SQL sources loaded contains ZERO hardcoded world aura anywhere!
        var emptySample = field.SampleAt("StartingValley_Center", 11f, 6f, 0f);
        Assert.Equal(0f, emptySample.Amount);

        // Placing a dynamic aura source (e.g., a burning fireplace or rack of swords) immediately radiates aura!
        var fireplace = new WorldAuraSource
        {
            Id = Guid.NewGuid(),
            ZoneId = "StartingValley_Center",
            Name = "Inn Fireplace",
            SourceKind = "Prop",
            X = 10f,
            Y = 10f,
            Z = 0f,
            Aspect = AuraAspects.Fire,
            PeakDensity = 1.4f,
            PeakAmount = 500f,
            Radius = 5f,
            RegenPerSecond = 25f
        };
        field.UpsertSource(fireplace);

        var active = field.SampleAt("StartingValley_Center", 10f, 10f, 0f);
        Assert.Equal(AuraAspects.Fire, active.Aspect);
        Assert.True(active.Amount >= 400f);

        // Cycling depletes the aura, and active sources with RegenPerSecond > 0 gradually replenish it!
        field.ConsumeAt("StartingValley_Center", 10f, 10f, 100f, 0f);
        var depleted = field.SampleAt("StartingValley_Center", 10f, 10f, 0f);
        Assert.True(depleted.Amount < active.Amount);

        field.StepRegeneration(2f);
        var regened = field.SampleAt("StartingValley_Center", 10f, 10f, 0f);
        Assert.True(regened.Amount > depleted.Amount);

        // Removing the source (e.g. extinguishing the fire or picking up the swords) immediately clears its aura!
        Assert.True(field.RemoveSource(fireplace.Id));
        var afterRemove = field.SampleAt("StartingValley_Center", 10f, 10f, 0f);
        Assert.Equal(0f, afterRemove.Amount);
    }

    [Fact]
    public void Combat_ScalesDamageByCoreDensity_AppliesWeaknesses_DestroysWalls_AndCratersTerrain()
    {
        // 1. CoreDensity scaling: Copper (150 density) hits much harder than fresh Foundation (0 density)!
        var (foundDmg, _) = CombatRules.ComputeDamage(28f, 0f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Player);
        var (copperDmg, _) = CombatRules.ComputeDamage(28f, 150f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Player);
        Assert.True(copperDmg > foundDmg * 2.0f, $"Expected Copper ({copperDmg}) to hit >2x harder than Foundation ({foundDmg}).");

        // 2. Elemental weaknesses: Fire shreds WoodWall (2.2x) vs resists StoneWall (0.65x); Earth shreds Terrain (2.4x)!
        var (fireWood, fireWoodTag) = CombatRules.ComputeDamage(24f, 120f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Wood);
        var (fireStone, fireStoneTag) = CombatRules.ComputeDamage(24f, 120f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Stone);
        Assert.Equal("WEAK!", fireWoodTag);
        Assert.Equal("RESIST", fireStoneTag);
        Assert.True(fireWood > fireStone * 3.0f);

        var (earthTerrain, earthTerrainTag) = CombatRules.ComputeDamage(24f, 120f, 1f, 1f, AuraAspects.Earth, DamageTargetMaterial.Terrain);
        var (fireTerrain, _) = CombatRules.ComputeDamage(24f, 120f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Terrain);
        Assert.Equal("WEAK!", earthTerrainTag);
        Assert.True(earthTerrain > fireTerrain * 4.0f);

        // 3. Live simulation: Copper Fire Striker destroys a WoodWall and queues SQL deletion!
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 2, 0, 0f, WorldTileTypes.WoodWall);
        var engine = new TickEngine(tickRatePerSecond: 30, worldMap: map);

        var fireCopper = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FlameCopper",
            Stage = "Copper",
            CoreAspect = AuraAspects.Fire,
            CoreDensity = 150f,
            MadraCurrent = 200f,
            MadraMax = 200f,
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f
        };
        engine.EnterWorld("conn-fire", fireCopper);
        engine.SetPlayerInput("conn-fire", new MovementInput(1f, 0f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-fire", MovementInput.Zero);

        // Cast Fire Striker twice -> 90 HP WoodWall shatters (2.2x Fire weakness)!
        Assert.True(engine.TryCastStriker("conn-fire", out _, out _));
        for (var i = 0; i < 25; i++) engine.StepOnce();
        Assert.True(engine.TryCastStriker("conn-fire", out _, out _));

        var (_, deletedTiles, _) = engine.DrainDirtyWorldGeometry();
        Assert.Contains(deletedTiles, d => d.TileX == 2 && d.TileY == 0);
        Assert.Equal(0, map.TileCount);

        // 4. Live simulation: Earth Copper blasts open ground -> craters terrain downward by -0.25 Z!
        var earthCopper = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "QuakeCopper",
            Stage = "Copper",
            CoreAspect = AuraAspects.Earth,
            CoreDensity = 180f,
            MadraCurrent = 200f,
            MadraMax = 200f,
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 5.5f,
            Z = 0f
        };
        engine.EnterWorld("conn-earth", earthCopper);
        engine.SetPlayerInput("conn-earth", new MovementInput(1f, 0f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-earth", MovementInput.Zero);

        Assert.True(engine.TryCastStriker("conn-earth", out _, out _));
        for (var i = 0; i < 25; i++) engine.StepOnce();
        Assert.True(engine.TryCastStriker("conn-earth", out _, out _));

        var (_, _, crateredVertices) = engine.DrainDirtyWorldGeometry();
        Assert.NotEmpty(crateredVertices);
        Assert.Contains(crateredVertices, v => v.Z < -0.1f);

        // 5. PvP Player Health Damage: FlameCopper strikes a Water Foundation player (1.35x counter!)
        var victim = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "WaterTarget",
            Stage = "Foundation",
            CoreAspect = AuraAspects.Water,
            CoreDensity = 0f,
            ZoneId = "StartingValley_Center",
            X = 3.0f,
            Y = 0.5f,
            Z = 0f
        };
        engine.EnterWorld("conn-victim", victim);
        for (var i = 0; i < 25; i++) engine.StepOnce();
        Assert.True(engine.TryCastStriker("conn-fire", out _, out _));

        engine.TryGetCharacterState("conn-victim", out var damagedVictim);
        Assert.NotNull(damagedVictim);
        Assert.True(damagedVictim!.Health < damagedVictim.MaxHealth,
            $"Expected player to take damage from Striker (hp={damagedVictim.Health}/{damagedVictim.MaxHealth}).");
        var snap = engine.BuildWorldSnapshotForConnection("conn-fire")!;
        Assert.NotNull(snap.DamageEvents);
        Assert.NotEmpty(snap.DamageEvents!);
    }

    [Fact]
    public void LiveTuning_RoundTripsSqlConfig_ScalesDensityGapHealthAndRatesLive()
    {
        // 1. Round-trip serialization to/from SQL ServerConfigs dictionary
        var custom = new GameTuningOptions
        {
            PlayerHealthMultiplier = 2.0f,
            GroundHealth = 250f,
            WallHealthMultiplier = 3.0f,
            AbilityDamageMultiplier = 1.25f,
            DensityDamageExponent = 2.5f,
            DensityStepPerStage = 0.85f,
            StrainMultiplier = 0.5f,
            PassiveMadraRegenMultiplier = 4.0f,
            CyclingIntakeMultiplier = 3.0f,
            FocusSpeedMultiplier = 5.0f,
            MadraCapExpansionMultiplier = 3.5f,
            MoveSpeedMultiplier = 1.5f
        };

        var dict = custom.ToConfigDictionary();
        Assert.True(dict.Count >= 22);
        var hydrated = GameTuningOptions.FromConfigDictionary(dict);
        Assert.Equal(2.0f, hydrated.PlayerHealthMultiplier);
        Assert.Equal(250f, hydrated.GroundHealth);
        Assert.Equal(3.0f, hydrated.WallHealthMultiplier);
        Assert.Equal(2.5f, hydrated.DensityDamageExponent);
        Assert.Equal(5.0f, hydrated.FocusSpeedMultiplier);

        // 2. Exponential density gap: with Exponent 2.5 & Step 0.85, Jade (300) deals >5x Copper (100)!
        var (copperDmg, _) = CombatRules.ComputeDamage(28f, 100f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Player, tuning: hydrated);
        var (jadeDmg, _) = CombatRules.ComputeDamage(28f, 300f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Player, tuning: hydrated);
        Assert.True(jadeDmg > copperDmg * 5.0f,
            $"Expected steep tuning to make Jade ({jadeDmg}) hit >5x Copper ({copperDmg}).");

        // 3. Live TickEngine tuning updates online players' MaxHealth, wall MaxHealth, and Focus/Strain rates!
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 2, 0, 0f, WorldTileTypes.WoodWall);
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);

        var ch = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "TunedMonk",
            Stage = "Copper",
            CoreAspect = AuraAspects.Pure,
            CoreDensity = 100f,
            MadraCurrent = 80f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f
        };
        engine.EnterWorld("conn-tune", ch);

        engine.TryGetCharacterState("conn-tune", out var beforeState);
        // CON (stage + Pure affinity) soft-scales MaxHealth above the Copper stage floor.
        var expectedBefore = PlayerStatRules.ResolveMaxHealth(ch, GameTuningOptions.Default);
        Assert.Equal(expectedBefore, beforeState!.MaxHealth);

        engine.UpdateTuning(hydrated);

        // Online player MaxHealth rescales with PlayerHealthMultiplier (×2) and CON.
        engine.TryGetCharacterState("conn-tune", out var afterState);
        var expectedAfter = PlayerStatRules.ResolveMaxHealth(ch, hydrated);
        Assert.Equal(expectedAfter, afterState!.MaxHealth);
        Assert.Equal(expectedAfter, afterState.Health);

        // Placed WoodWall immediately scales from 180 -> 540 MaxHealth (global XY via Center placement)!
        var center = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.Center);
        var wallGX = center.ToGlobalTileX(2);
        var wallGY = center.ToGlobalTileY(0);
        var snapAfter = engine.BuildWorldSnapshotForConnection("conn-tune")!;
        var wallSnap = Assert.Single(snapAfter.WorldTiles!, t => t.TileX == wallGX && t.TileY == wallGY);
        Assert.Equal(540f, wallSnap.MaxHealth);
        Assert.Equal(540f, wallSnap.Health);

        // Focus speed 5x + Strain 0.5x applies live on ticks
        engine.SetCoreAction("conn-tune", CoreAction.Focus);
        for (var i = 0; i < 20; i++) engine.StepOnce(); // 1 second
        engine.TryGetCharacterState("conn-tune", out var focusedState);
        Assert.True(focusedState!.CoreDensity > 100.5f, $"Expected 5x focus speed to gain >0.5 density in 1s (got {focusedState.CoreDensity}).");
        Assert.True(focusedState.ChannelHeat < 2.2f, $"Expected 0.5x strain to stay low after 1s focus (got {focusedState.ChannelHeat}).");
    }

    [Fact]
    public void TuningPresets_PersistIndependentEditsPerPreset_AndSupportCustomPresets()
    {
        // Seed all built-in factory presets into a simulated ServerConfigs dictionary
        var sqlConfigs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var preset in TuningPresetStore.BuildFactoryPresets())
        {
            foreach (var (k, v) in TuningPresetStore.ToConfigEntries(preset))
            {
                sqlConfigs[k] = v;
            }
        }

        // Modify "fast-test" FocusSpeedMultiplier from 15.0 -> 2.75 and save it back
        var loaded = TuningPresetStore.LoadPresetsFromConfigs(sqlConfigs);
        var fast = Assert.Single(loaded, p => p.Id == "fast-test");
        Assert.Equal(15.0f, fast.Values.FocusSpeedMultiplier);

        var modifiedFast = fast with { Values = fast.Values with { FocusSpeedMultiplier = 2.75f, MoveSpeedMultiplier = 1.8f } };
        foreach (var (k, v) in TuningPresetStore.ToConfigEntries(modifiedFast))
        {
            sqlConfigs[k] = v;
        }

        // Also add a custom preset ("Live Prod")
        var liveProd = new TuningPreset(
            TuningPresetStore.NormalizeId("Live Prod"),
            "Live Prod",
            IsBuiltIn: false,
            Values: GameTuningOptions.Default with { DensityDamageExponent = 2.2f, GroundHealth = 180f });
        foreach (var (k, v) in TuningPresetStore.ToConfigEntries(liveProd))
        {
            sqlConfigs[k] = v;
        }

        // Re-load all presets: Fast Testing keeps 2.75/1.8, Balanced stays 1.0, and Live Prod exists as custom!
        var reloaded = TuningPresetStore.LoadPresetsFromConfigs(sqlConfigs);
        Assert.Equal(4, reloaded.Count);

        var reloadedFast = Assert.Single(reloaded, p => p.Id == "fast-test");
        Assert.Equal(2.75f, reloadedFast.Values.FocusSpeedMultiplier);
        Assert.Equal(1.8f, reloadedFast.Values.MoveSpeedMultiplier);
        Assert.True(reloadedFast.IsBuiltIn);

        var reloadedBalanced = Assert.Single(reloaded, p => p.Id == "balanced");
        Assert.Equal(1.0f, reloadedBalanced.Values.FocusSpeedMultiplier);

        var reloadedCustom = Assert.Single(reloaded, p => p.Id == "live-prod");
        Assert.Equal("Live Prod", reloadedCustom.Name);
        Assert.False(reloadedCustom.IsBuiltIn);
        Assert.Equal(2.2f, reloadedCustom.Values.DensityDamageExponent);
        Assert.Equal(180f, reloadedCustom.Values.GroundHealth);
    }
}
