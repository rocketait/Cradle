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

        // Verify WorldTiles snapshot reflects live SetWorldTile additions & erasures!
        var snap = engine.BuildWorldSnapshotForConnection("conn-ray")!;
        Assert.NotNull(snap.WorldTiles);
        Assert.Contains(snap.WorldTiles!, t => t.TileX == 3 && t.TileY == 0 && t.TileType == WorldTileTypes.StoneWall);

        engine.SetWorldTile("StartingValley_Center", 3, 0, 0f, WorldTileTypes.Empty);
        var snapAfterErase = engine.BuildWorldSnapshotForConnection("conn-ray")!;
        Assert.DoesNotContain(snapAfterErase.WorldTiles!, t => t.TileX == 3 && t.TileY == 0);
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
}
