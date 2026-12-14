using Game.Core.Models;
using Game.Core.Simulation;
using Game.Core.Spatial;
using Xunit;

namespace Game.Tests;

public class SacredValleyFactionsTests
{
    [Fact]
    public void AffiliationCatalog_CoversRequiredClansAndSchools()
    {
        Assert.Contains(AffiliationCatalog.Clans, c => c.Id == AffiliationCatalog.Ids.Wei);
        Assert.Contains(AffiliationCatalog.Clans, c => c.Id == AffiliationCatalog.Ids.Li);
        Assert.Contains(AffiliationCatalog.Clans, c => c.Id == AffiliationCatalog.Ids.Kazan);
        Assert.Contains(AffiliationCatalog.Clans, c => c.Id == AffiliationCatalog.Ids.Clanless);

        Assert.Equal(4, AffiliationCatalog.Schools.Count);
        Assert.Contains(AffiliationCatalog.Schools, s => s.Id == AffiliationCatalog.Ids.HeavensGlory);
        Assert.Contains(AffiliationCatalog.Schools, s => s.Id == AffiliationCatalog.Ids.GoldenSword);
        Assert.Contains(AffiliationCatalog.Schools, s => s.Id == AffiliationCatalog.Ids.FallenLeaf);
        Assert.Contains(AffiliationCatalog.Schools, s => s.Id == AffiliationCatalog.Ids.HolyWind);
    }

    [Fact]
    public void AuraAspects_IncludesSacredValleyAspects_AndAliases()
    {
        Assert.Equal(AuraAspects.Light, AuraAspects.Normalize("Light"));
        Assert.Equal(AuraAspects.Dreams, AuraAspects.Normalize("Dream"));
        Assert.Equal(AuraAspects.Venom, AuraAspects.Normalize("Poison"));
        Assert.Equal(AuraAspects.Heat, AuraAspects.Normalize("Heat"));
        Assert.True(AuraAspects.IsValidWorldAura(AuraAspects.Light));
        Assert.False(AuraAspects.AreOpposites(AuraAspects.Light, AuraAspects.Dreams));
        Assert.False(AuraAspects.AreOpposites(AuraAspects.Light, AuraAspects.Heat));
        Assert.True(AuraAspects.AreOpposites(AuraAspects.Heat, AuraAspects.Water));
    }

    [Fact]
    public void WeiPathGoal_IsLightAndDreams_WhileCoreStaysPureAtCreateLogic()
    {
        var goal = AffiliationCatalog.BuildPathGoalJson(AffiliationCatalog.Ids.Wei, null);
        Assert.False(string.IsNullOrWhiteSpace(goal));
        var mix = CoreAspectMix.Parse(goal);
        Assert.True(CoreAspectMix.GetWeight(mix, AuraAspects.Light) > 0.4f);
        Assert.True(CoreAspectMix.GetWeight(mix, AuraAspects.Dreams) > 0.3f);

        var signatures = AffiliationCatalog.ResolveSignatureTechniqueIds(AffiliationCatalog.Ids.Wei, null);
        Assert.Contains("wei-foxfire-flash", signatures);
        Assert.All(signatures, id => Assert.NotNull(TechniqueCatalog.GetById(id)));
    }

    [Fact]
    public void TechniqueCatalog_SurfacesAffiliationSignaturesWhilePure()
    {
        var sig = PersonalPathSignature.FromSeed(42);
        var pureOnly = TechniqueCatalog.GetPersonalizedForAspects([AuraAspects.Pure], sig);
        Assert.All(pureOnly, bp => Assert.Equal(AuraAspects.Pure, bp.Aspect));

        var withWei = TechniqueCatalog.GetPersonalizedForAspects(
            [AuraAspects.Pure],
            sig,
            AffiliationCatalog.ResolveSignatureTechniqueIds(AffiliationCatalog.Ids.Wei, null));
        Assert.Contains(withWei, bp => bp.Id == "wei-foxfire-flash");
        Assert.Contains(withWei, bp => bp.Aspect == AuraAspects.Light || bp.Aspect == AuraAspects.Dreams);
    }

    [Fact]
    public void SacredValleyZoneCatalog_HasFactionAndBorderZones()
    {
        Assert.True(SacredValleyZoneCatalog.IsKnown(SacredValleyZoneCatalog.Ids.Wei));
        Assert.True(SacredValleyZoneCatalog.IsKnown(SacredValleyZoneCatalog.Ids.HeavensGlory));
        Assert.True(SacredValleyZoneCatalog.IsKnown(SacredValleyZoneCatalog.Ids.BorderVenture));
        Assert.True(SacredValleyZoneCatalog.IsKnown(SacredValleyZoneCatalog.Ids.SevenYearFestival));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, SacredValleyZoneCatalog.ResolveHomeZoneId(AffiliationCatalog.Ids.Wei, null));
        Assert.Equal(
            SacredValleyZoneCatalog.Ids.FallenLeaf,
            SacredValleyZoneCatalog.ResolveHomeZoneId(AffiliationCatalog.Ids.Wei, AffiliationCatalog.Ids.FallenLeaf));
        Assert.True(SacredValleyZoneCatalog.AreConnected(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.BorderSamara));
        Assert.True(SacredValleyZoneCatalog.AreConnected(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.SevenYearFestival));
        Assert.True(SacredValleyZoneCatalog.AreConnected(
            SacredValleyZoneCatalog.Ids.Floor,
            SacredValleyZoneCatalog.Ids.SevenYearFestival));
        Assert.False(SacredValleyZoneCatalog.AreConnected(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.GoldenSword));

        var festival = SacredValleyZoneCatalog.Get(SacredValleyZoneCatalog.Ids.SevenYearFestival);
        Assert.NotNull(festival);
        Assert.Equal(SacredValleyZoneKind.Festival, festival!.Kind);
        Assert.Null(festival.AffiliationId);
    }

    [Fact]
    public void SevenYearFestival_BuildsOrusArenaWithClanSeatingAndSchoolBox()
    {
        var tiles = SacredValleyZoneCatalog.BuildFestivalArenaTiles(SacredValleyZoneCatalog.Ids.SevenYearFestival);
        Assert.NotEmpty(tiles);
        Assert.Contains(tiles, t => t.TileType == WorldTileTypes.WoodFloor);
        Assert.Contains(tiles, t => t.TileType == WorldTileTypes.WoodWall);
        Assert.Contains(tiles, t => t.TileType == WorldTileTypes.Railing);
        Assert.Contains(tiles, t => t.TileType == WorldTileTypes.StoneFloor); // gathering plaza
        // School gallery is raised north of arena.
        Assert.Contains(tiles, t => t.TileY >= 8 && t.Z >= 0.45f && t.TileType == WorldTileTypes.WoodFloor);
        // Clan seating banks exist off the ring.
        Assert.Contains(tiles, t => t.TileX >= 7 && t.TileY >= 3 && t.TileType == WorldTileTypes.WoodFloor);
        Assert.Contains(tiles, t => t.TileX <= -7 && t.TileY <= -4 && t.TileType == WorldTileTypes.WoodFloor);

        var aura = SacredValleyZoneCatalog.BuildZoneAuraSources(SacredValleyZoneCatalog.Ids.SevenYearFestival);
        Assert.Contains(aura, a => a.Aspect == AuraAspects.Light);
        Assert.Contains(aura, a => a.Aspect == AuraAspects.Force);

        Assert.Contains(
            SacredValleyNpcCatalog.BuildAll(),
            n => n.ZoneId == SacredValleyZoneCatalog.Ids.SevenYearFestival &&
                 n.Id == SacredValleyNpcCatalog.FestivalHostId);
        Assert.NotEmpty(SacredValleyNpcCatalog.BuildFestivalHomes(SacredValleyZoneCatalog.Ids.SevenYearFestival));
    }

    [Fact]
    public void Teacher_WalksHome_WhenNightSleepDuty()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        engine.LoadNpcs(SacredValleyNpcCatalog.BuildAll());
        engine.SetWorldTimeOfDayHours(10f);

        // Day: walk Wei teacher from home toward the Teach post.
        for (var i = 0; i < 400; i++)
        {
            engine.StepOnce();
        }

        var day = engine.GetNpcSnapshots().First(n => n.NpcId == SacredValleyNpcCatalog.WeiTeacherId);
        Assert.Equal(NpcDutyKinds.Teach, day.CurrentDuty);
        Assert.True(MathF.Abs(day.X - 3f) < 1.2f && MathF.Abs(day.Y - 2f) < 1.2f);

        engine.SetWorldTimeOfDayHours(22f);
        for (var i = 0; i < 500; i++)
        {
            engine.StepOnce();
        }

        var night = engine.GetNpcSnapshots().First(n => n.NpcId == SacredValleyNpcCatalog.WeiTeacherId);
        Assert.Equal(NpcDutyKinds.Sleep, night.CurrentDuty);
        Assert.True(MathF.Abs(night.X - (-9f)) < 0.35f && MathF.Abs(night.Y - 0f) < 0.35f);
    }

    [Fact]
    public void FactionZoneBuilders_ProduceIsolatedTilesAndAura()
    {
        var weiTiles = SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Wei);
        var liTiles = SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Li);
        Assert.NotEmpty(weiTiles);
        Assert.All(weiTiles, t => Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, t.ZoneId));
        Assert.All(liTiles, t => Assert.Equal(SacredValleyZoneCatalog.Ids.Li, t.ZoneId));

        Assert.Equal(liTiles.Count, SacredValleyZoneCatalog.BuildLiVillage().Count);
        Assert.True(liTiles.Count > 80);
        Assert.Contains(liTiles, t => t.TileX == -2 && t.TileY == 4 && WorldTileTypes.IsFloor(t.TileType));
        Assert.Contains(liTiles, t => t.TileY == -10 && t.TileX == 0 && WorldTileTypes.IsFloor(t.TileType));
        Assert.Contains(liTiles, t => t.TileY == -10 && t.TileX == -3 && WorldTileTypes.IsWall(t.TileType));
        Assert.NotEmpty(SacredValleyZoneCatalog.BuildLiVillagePads());
        // Wei village: spiral center tower + ring + connected corner towers + forest.
        Assert.True(weiTiles.Count > liTiles.Count + 50);
        Assert.Contains(weiTiles, t => t.TileX == 0 && t.TileY == 0 && t.Z >= 6.5f);
        // First spiral stair is mid-south (just inside the door), not a corner.
        Assert.Contains(weiTiles, t =>
            t.TileX == 0 && t.TileY == -1 && t.TileType == WorldTileTypes.StairsSouth && t.Z < 0.5f);
        Assert.DoesNotContain(weiTiles, t =>
            t.TileX == 1 && t.TileY == 1 && t.TileType == WorldTileTypes.StairsNorth && t.Z < 0.5f);
        Assert.Contains(weiTiles, t => WorldTileTypes.IsNaturalProp(t.TileType));
        Assert.Equal(weiTiles.Count, SacredValleyZoneCatalog.BuildWeiVillage().Count);

        var kazanTiles = SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Kazan);
        Assert.Equal(kazanTiles.Count, SacredValleyZoneCatalog.BuildKazanVillage().Count);
        Assert.All(kazanTiles, t => Assert.Equal(SacredValleyZoneCatalog.Ids.Kazan, t.ZoneId));
        // Mountain mine dugouts — denser than Li camp, still below Wei forest ring.
        Assert.True(kazanTiles.Count > liTiles.Count);
        Assert.True(weiTiles.Count > kazanTiles.Count + 50);
        Assert.Contains(kazanTiles, t =>
            t.TileX == -2 && t.TileY == 4 && t.TileType == WorldTileTypes.StoneFloor && t.Z == 0f);
        Assert.Contains(kazanTiles, t =>
            t.TileX == -4 && t.TileY == 0 && t.TileType == WorldTileTypes.StairsEast && t.Z == -1f); // adit stairs
        Assert.Contains(kazanTiles, t =>
            t.TileX == -8 && t.TileY == 0 && t.TileType == WorldTileTypes.StoneFloor && t.Z == -1f); // undercroft gallery
        Assert.Contains(kazanTiles, t =>
            t.TileX == -11 && t.TileY == 0 && t.TileType == WorldTileTypes.StoneFloor && t.Z == -1f); // Heartstone
        Assert.Contains(kazanTiles, t => t.Z >= 0.9f && t.TileType == WorldTileTypes.StoneWall); // undercroft roof / cliff
        Assert.Contains(kazanTiles, t => WorldTileTypes.IsNaturalProp(t.TileType));
        Assert.NotEmpty(SacredValleyZoneCatalog.BuildKazanVillagePads());

        var weiAura = SacredValleyZoneCatalog.BuildZoneAuraSources(SacredValleyZoneCatalog.Ids.Wei);
        Assert.Contains(weiAura, a => a.Aspect == AuraAspects.Light || a.Aspect == AuraAspects.Dreams);

        var map = new WorldMap();
        map.LoadTiles(weiTiles.Concat(liTiles).Concat(kazanTiles).ToArray());
        Assert.True(map.TileCount >= weiTiles.Count + liTiles.Count + kazanTiles.Count);
    }

    [Fact]
    public void KazanVillage_PadsFlatten_AndMineDugoutsAreStandable()
    {
        var map = new WorldMap();
        map.LoadTiles(SacredValleyZoneCatalog.BuildKazanVillage());
        map.LoadTerrainVertices(SacredValleyZoneCatalog.BuildKazanVillagePads());
        const string zone = SacredValleyZoneCatalog.Ids.Kazan;

        // Mira dugout door (-2,5) and interior (-2,4) share surface pad Z 0.
        Assert.True(map.CanStandAt(zone, -1.5f, 5.5f, 0f, out var doorZ));
        Assert.True(map.CanStandAt(zone, -1.5f, 4.5f, doorZ, out var insideZ));
        Assert.True(MathF.Abs(insideZ - doorZ) <= WorldMap.MaxStepHeight);

        // Plaza → StairsEast adit → undercroft gallery → Heartstone (walk west down the ramp).
        // Step in ~0.2 X increments so each stair height delta stays within MaxStepHeight.
        var z = 0f;
        foreach (var x in new[] { -2.5f, -3.05f, -3.25f, -3.45f, -3.65f, -3.85f, -3.95f, -4.5f, -8.5f, -10.5f })
        {
            Assert.True(map.CanStandAt(zone, x, 0.5f, z, out z), $"adit path blocked at x={x} fromZ={z}");
        }

        Assert.True(z <= -0.9f);

        // Contiguous surface terrace under dugouts; mountain plateau over undercroft (not flat pads at Z0).
        Assert.Equal(0f, map.GetTerrainVertexZ(zone, -2, 5));
        Assert.Equal(0f, map.GetTerrainVertexZ(zone, 5, 6));
        Assert.Equal(0f, map.GetTerrainVertexZ(zone, 0, 0));
        Assert.True(map.GetTerrainVertexZ(zone, -10, 0) >= 1.4f);
        Assert.True(map.GetTerrainSlopeMagnitude(zone, 0.5f, 0.5f) <= 0.05f);
        Assert.True(map.GetTerrainSlopeMagnitude(zone, 5.5f, 6.5f) <= 0.05f);
    }

    [Fact]
    public void KazanVillage_SurfaceBuildingsShareFlatPad_UndercroftIsBelowMountain()
    {
        var tiles = SacredValleyZoneCatalog.BuildKazanVillage();
        var pads = SacredValleyZoneCatalog.BuildKazanVillagePads();
        var map = new WorldMap();
        map.LoadTiles(tiles);
        map.LoadTerrainVertices(pads);
        const string zone = SacredValleyZoneCatalog.Ids.Kazan;

        // Surface architecture sits on Z=0; deep halls sit at Z=-1 under raised rock.
        Assert.All(
            tiles.Where(t => t.TileX >= -3 && t.TileX <= 6 && t.TileY >= -5 && t.TileY <= 9 &&
                             WorldTileTypes.IsFloor(t.TileType)),
            t => Assert.Equal(0f, t.Z));
        Assert.Contains(tiles, t => t.TileX == -10 && t.TileY == -4 && t.TileType == WorldTileTypes.StoneFloor && t.Z == -1f);
        Assert.True(map.GetTerrainHeight(zone, -10.5f, 0.5f) >= 1.4f);
        Assert.True(map.GetTerrainHeight(zone, -10.5f, 0.5f) - (-1f) >= 1f);

        // Ressa / Tam / Pell homes are on the flat terrace (not west mountain slope).
        Assert.True(map.CanStandAt(zone, 5.5f, 6.5f, 0f, out _));
        Assert.True(map.CanStandAt(zone, 2.5f, 5.5f, 0f, out _));
        Assert.True(map.CanStandAt(zone, 5.5f, 3.5f, 0f, out _));
    }

    [Fact]
    public void LiVillage_PadsFlatten_GateAndCottageDoorsAreStandable()
    {
        var map = new WorldMap();
        map.LoadTiles(SacredValleyZoneCatalog.BuildLiVillage());
        map.LoadTerrainVertices(SacredValleyZoneCatalog.BuildLiVillagePads());
        const string zone = SacredValleyZoneCatalog.Ids.Li;

        // Saet cottage door (-2,5) and interior (-2,4) share one pad Z.
        Assert.True(map.CanStandAt(zone, -1.5f, 5.5f, 0f, out var doorZ));
        Assert.True(map.CanStandAt(zone, -1.5f, 4.5f, doorZ, out var insideZ));
        Assert.True(MathF.Abs(insideZ - doorZ) <= WorldMap.MaxStepHeight);

        // South gate throat: outside → gate floor → tunnel (y=-9) → inside path.
        Assert.True(map.CanStandAt(zone, 0.5f, -11.5f, 0f, out var approachZ));
        Assert.True(map.CanStandAt(zone, 0.5f, -9.5f, approachZ, out var gateZ));
        Assert.True(map.CanStandAt(zone, 0.5f, -8.5f, gateZ, out var throatZ));
        Assert.True(map.CanStandAt(zone, 0.5f, -7.5f, throatZ, out var insideGateZ));
        Assert.True(MathF.Abs(insideGateZ - gateZ) <= WorldMap.MaxStepHeight);

        // Markuth hall north door mid (~5,-4) into teach floor.
        Assert.True(map.CanStandAt(zone, 5.5f, -3.5f, 0f, out var hallDoorZ));
        Assert.True(map.CanStandAt(zone, 5.5f, -5.5f, hallDoorZ, out var hallInsideZ));
        Assert.True(MathF.Abs(hallInsideZ - hallDoorZ) <= WorldMap.MaxStepHeight);

        // Pad vertices pin Saet footprint flat.
        var padZ = SacredValleyZoneCatalog.ResolveLiPadZ(-2, 5);
        Assert.Equal(padZ, map.GetTerrainVertexZ(zone, -2, 5));
        Assert.Equal(padZ, map.GetTerrainVertexZ(zone, -1, 4));
    }

    [Fact]
    public void LiVillage_SouthGateTunnel_IsWalkable_AndWallsStayVisibleSolid()
    {
        var tiles = SacredValleyZoneCatalog.BuildLiVillage();
        var map = new WorldMap();
        map.LoadTiles(tiles);
        map.LoadTerrainVertices(SacredValleyZoneCatalog.BuildLiVillagePads());
        const string zone = SacredValleyZoneCatalog.Ids.Li;

        // Continuous walk from approach road through the gate into town.
        float z = 0f;
        float x = 0.5f;
        float y = -13.5f;
        Assert.True(map.CanStandAt(zone, x, y, z, out z));
        var entered = false;
        for (var i = 0; i < 60; i++)
        {
            var (nx, ny, nz) = map.ResolveMovement(zone, x, y, z, x, y + 0.2f);
            Assert.False(Math.Abs(ny - y) < 0.001f && Math.Abs(nx - x) < 0.001f,
                $"Stuck leaving Li south gate at ({x:F2},{y:F2}) step {i}");
            x = nx;
            y = ny;
            z = nz;
            if (y > -6.5f)
            {
                entered = true;
                break;
            }
        }

        Assert.True(entered, "Expected to walk through south gate into Li town");

        // Intentional wall segments remain solid (west / east / north / gate towers).
        Assert.False(map.CanStandAt(zone, -9.5f, 0.5f, 0f, out _));
        Assert.False(map.CanStandAt(zone, 10.5f, 0.5f, 0f, out _));
        Assert.False(map.CanStandAt(zone, 0.5f, 10.5f, 0f, out _));
        Assert.False(map.CanStandAt(zone, -1.5f, -9.5f, 0f, out _)); // tower (-2,-10)

        // No wall tiles buried under pad terrain (client hides subterranean → invisible collision).
        foreach (var tile in tiles.Where(t => WorldTileTypes.IsWall(t.TileType)))
        {
            var terrain = map.GetTerrainHeight(zone, tile.TileX + 0.5f, tile.TileY + 0.5f);
            Assert.True(
                tile.Z >= terrain - 0.15f,
                $"Invisible wall at ({tile.TileX},{tile.TileY}) Z={tile.Z} terrain={terrain}");
        }

        // Throat cells are floors, not the V1 loft south wall.
        Assert.Contains(tiles, t => t.TileX == 0 && t.TileY == -9 && t.TileType == WorldTileTypes.StoneFloor);
        Assert.Contains(tiles, t => t.TileX == -1 && t.TileY == -9 && t.TileType == WorldTileTypes.StoneFloor);
        Assert.Contains(tiles, t => t.TileX == 1 && t.TileY == -9 && t.TileType == WorldTileTypes.StoneFloor);
    }

    [Fact]
    public void WeiVillage_CornerTowersAndCenterSpiral_AreWalkable()
    {
        var map = new WorldMap();
        map.LoadTiles(SacredValleyZoneCatalog.BuildWeiVillage());
        const string zone = SacredValleyZoneCatalog.Ids.Wei;

        // SW: ring (-7,-9) → east door (-8,-9) → StairsWest (-9,-9) → loft.
        Assert.True(ClimbAlong(map, zone, -6.5f, -8.5f, dx: -0.08f, dy: 0f, minZGain: 0.7f), "SW corner tower");
        Assert.True(ClimbAlong(map, zone, 6.5f, -8.5f, dx: 0.08f, dy: 0f, minZGain: 0.7f), "SE corner tower");
        Assert.True(ClimbAlong(map, zone, -8.5f, 6.5f, dx: 0f, dy: 0.08f, minZGain: 0.7f), "NW corner tower");
        Assert.True(ClimbAlong(map, zone, 6.5f, 9.5f, dx: 0.08f, dy: 0f, minZGain: 0.7f), "NE corner tower");

        // Center: south door (0,-2) → mid-side StairsSouth (0,-1) → landing (0,0).
        Assert.True(map.CanStandAt(zone, 0.5f, -1.5f, 0f, out var doorZ));
        Assert.True(ClimbAlong(map, zone, 0.5f, -1.2f, dx: 0f, dy: 0.05f, minZGain: 0.7f, startZ: doorZ), "center spiral");
    }

    private static bool ClimbAlong(
        WorldMap map,
        string zone,
        float startX,
        float startY,
        float dx,
        float dy,
        float minZGain,
        float? startZ = null)
    {
        var z = startZ ?? 0f;
        if (!map.CanStandAt(zone, startX, startY, z, out z))
        {
            return false;
        }

        var x = startX;
        var y = startY;
        var baseZ = z;
        for (var i = 0; i < 60; i++)
        {
            var (nx, ny, nz) = map.ResolveMovement(zone, x, y, z, x + dx, y + dy);
            if (MathF.Abs(nx - x) < 0.001f && MathF.Abs(ny - y) < 0.001f && MathF.Abs(nz - z) < 0.001f)
            {
                return nz - baseZ >= minZGain;
            }

            x = nx;
            y = ny;
            z = nz;
            if (z - baseZ >= minZGain)
            {
                return true;
            }
        }

        return z - baseZ >= minZGain;
    }

    [Fact]
    public void SacredValleyNpcCatalog_HasTeachersWithHomesAndSleep()
    {
        var npcs = SacredValleyNpcCatalog.BuildAll();
        Assert.True(npcs.Count >= 25);
        Assert.Contains(npcs, n => n.Role == NpcRoles.CrafterTeacher && n.TeachRecipeIds is { Count: > 0 });
        Assert.Contains(npcs, n => n.Role == NpcRoles.SacredArtsTeacher && n.TeachTechniqueIds is { Count: > 0 });
        Assert.Contains(npcs, n => n.Id == SacredValleyNpcCatalog.WeiGateWatchId && n.Role == NpcRoles.Guard);
        Assert.Equal(6, npcs.Count(n => n.ZoneId == SacredValleyZoneCatalog.Ids.Wei));
        Assert.Equal(7, npcs.Count(n => n.ZoneId == SacredValleyZoneCatalog.Ids.Kazan));
        Assert.Equal(7, npcs.Count(n => n.ZoneId == SacredValleyZoneCatalog.Ids.Li));
        Assert.Contains(npcs, n => n.Id == SacredValleyNpcCatalog.KazanGateWatchId && n.Role == NpcRoles.Guard);
        Assert.Contains(npcs, n => n.Id == SacredValleyNpcCatalog.LiGateWatchId && n.Role == NpcRoles.Guard);
        Assert.Contains(npcs, n =>
            n.TemplateId == "li-teacher-markuthline" &&
            n.OfferedQuestIds.Contains("li-join-serpent-gift") &&
            n.OfferedQuestIds.Contains("li-lesson-serpents-fang") &&
            n.TeachTechniqueIds!.Contains("pure-empty-palm"));
        Assert.Contains(npcs, n => n.TemplateId == "kazan-villager-mira" && n.OfferedQuestIds.Contains(QuestCatalog.KazanMadraBowlId));
        Assert.Contains(npcs, n =>
            n.TemplateId == "kazan-teacher-heartstone" &&
            n.OfferedQuestIds.Contains("kazan-join-ore-tithe") &&
            n.OfferedQuestIds.Contains("kazan-lesson-stone-hammer") &&
            n.TeachTechniqueIds!.Contains("pure-empty-palm"));
        var wildlife = SacredBeastCatalog.BuildWeiWildlife();
        Assert.True(wildlife.Count >= 6);
        Assert.All(wildlife, n => Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, n.ZoneId));
        Assert.All(npcs, n =>
        {
            Assert.Contains(n.Schedule, e => e.DutyKind == NpcDutyKinds.Sleep);
            var sleep = n.Schedule.First(e => e.DutyKind == NpcDutyKinds.Sleep);
            Assert.Equal(n.HomeX, sleep.WaypointX);
            Assert.Equal(n.HomeY, sleep.WaypointY);
        });
        Assert.NotEmpty(SacredValleyNpcCatalog.BuildSettlementHomes(SacredValleyZoneCatalog.Ids.Wei));
    }

    [Fact]
    public void Teacher_JoinAndTechnique_RequireQuestOrRep_NotDropdown()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        engine.LoadNpcs(SacredValleyNpcCatalog.BuildAll());
        engine.SetWorldTimeOfDayHours(10f);

        var coreId = Guid.NewGuid();
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Seeker",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            ClanId = AffiliationCatalog.Ids.Clanless,
            // Teachers spawn at Home until they walk to the Teach post — stand at home for the lesson.
            X = -9f,
            Y = 0f,
            ResonanceSeed = 3,
            ActiveCoreId = coreId,
            Cores =
            [
                new PlayerCore
                {
                    Id = coreId,
                    Name = "Primary",
                    AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Pure),
                    MadraCurrent = 50f,
                    MadraMax = 100f
                }
            ]
        };

        // Blocked before join standing.
        engine.EnterWorld("conn-learn-blocked", character.Clone());
        var blocked = engine.LearnFromNpc(
            "conn-learn-blocked",
            SacredValleyNpcCatalog.WeiTeacherId,
            NpcTeachKinds.ClanPath,
            AffiliationCatalog.Ids.Wei);
        Assert.False(blocked.Success);

        FactionReputationRules.Add(character, AffiliationCatalog.Ids.Wei, FactionReputationRules.JoinReputationThreshold);
        FactionReputationRules.TryAddTeachUnlock(character, "wei-foxfire-flash");
        engine.EnterWorld("conn-learn", character);

        var learnPath = engine.LearnFromNpc(
            "conn-learn",
            SacredValleyNpcCatalog.WeiTeacherId,
            NpcTeachKinds.ClanPath,
            AffiliationCatalog.Ids.Wei);
        Assert.True(learnPath.Success, learnPath.Message);

        Assert.True(engine.TryGetCharacterState("conn-learn", out var afterPath));
        Assert.Equal(AffiliationCatalog.Ids.Wei, afterPath!.ClanId);
        Assert.Null(afterPath.SchoolId);
        Assert.False(string.IsNullOrWhiteSpace(afterPath.EnsureActiveCore().TargetAspectRatioJson));

        var learnTech = engine.LearnFromNpc(
            "conn-learn",
            SacredValleyNpcCatalog.WeiTeacherId,
            NpcTeachKinds.Technique,
            "wei-foxfire-flash");
        Assert.True(learnTech.Success, learnTech.Message);
        Assert.True(engine.TryGetCharacterState("conn-learn", out var afterTech));
        Assert.True(DiscoveryArts.HasTechnique(afterTech!, "wei-foxfire-flash"));
    }

    [Fact]
    public void StartingClanRoll_IsWeiHeavy_AndOnlyValleyClans()
    {
        Assert.True(AffiliationCatalog.IsStartingClan(AffiliationCatalog.Ids.Wei));
        Assert.False(AffiliationCatalog.IsStartingClan(AffiliationCatalog.Ids.HeavensGlory));
        Assert.Equal(AffiliationCatalog.Ids.Wei, AffiliationCatalog.ResolveStartingClanId("wei"));
        Assert.Null(AffiliationCatalog.ResolveStartingClanId("heavens-glory"));

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var rng = new Random(42);
        for (var i = 0; i < 1000; i++)
        {
            var id = AffiliationCatalog.ResolveStartingClanId(null, rng)!;
            counts[id] = counts.GetValueOrDefault(id) + 1;
        }

        Assert.True(counts[AffiliationCatalog.Ids.Wei] > counts[AffiliationCatalog.Ids.Li]);
        Assert.True(counts[AffiliationCatalog.Ids.Wei] > counts[AffiliationCatalog.Ids.Kazan]);
    }

    [Fact]
    public void ZoneDanger_IsLowestInClanHearts_HighestAtSchools()
    {
        var clan = SacredValleyZoneCatalog.GetDangerMultiplier(SacredValleyZoneCatalog.Ids.Wei);
        var border = SacredValleyZoneCatalog.GetDangerMultiplier(SacredValleyZoneCatalog.Ids.BorderSamara);
        var school = SacredValleyZoneCatalog.GetDangerMultiplier(SacredValleyZoneCatalog.Ids.HeavensGlory);
        Assert.True(clan < border);
        Assert.True(border < school);
    }

    [Fact]
    public void PrimaryFaction_JoinClearsSchool_AndSwitchKeepsRep()
    {
        var ch = new PlayerCharacter { ClanId = AffiliationCatalog.Ids.Clanless };
        FactionReputationRules.Add(ch, AffiliationCatalog.Ids.Wei, 30);
        Assert.True(FactionReputationRules.TrySetPrimaryFaction(ch, AffiliationCatalog.Ids.Wei, out _));
        Assert.Equal(AffiliationCatalog.Ids.Wei, ch.ClanId);
        Assert.Null(ch.SchoolId);

        FactionReputationRules.Add(ch, AffiliationCatalog.Ids.HeavensGlory, 30);
        Assert.True(FactionReputationRules.TrySetPrimaryFaction(ch, AffiliationCatalog.Ids.HeavensGlory, out _));
        Assert.Equal(AffiliationCatalog.Ids.Clanless, ch.ClanId);
        Assert.Equal(AffiliationCatalog.Ids.HeavensGlory, ch.SchoolId);
        Assert.True(FactionReputationRules.Get(ch, AffiliationCatalog.Ids.Wei) >= FactionReputationRules.SwitchBonusToFormer);
    }

    [Fact]
    public void TickEngine_TravelToConnectedZone_UpdatesCharacterZone()
    {
        var tiles = SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Wei)
            .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.BorderSamara))
            .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.HeavensGlory))
            .ToArray();
        var map = new WorldMap();
        map.LoadTiles(tiles);

        var engine = new TickEngine(worldMap: map);
        engine.LoadAuraSources(
            SacredValleyZoneCatalog.BuildZoneAuraSources(SacredValleyZoneCatalog.Ids.Wei)
                .Concat(SacredValleyZoneCatalog.BuildZoneAuraSources(SacredValleyZoneCatalog.Ids.BorderSamara))
                .Concat(SacredValleyZoneCatalog.BuildZoneAuraSources(SacredValleyZoneCatalog.Ids.HeavensGlory)));

        var coreId = Guid.NewGuid();
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "WeiScout",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            ClanId = AffiliationCatalog.Ids.Wei,
            CoreAspect = AuraAspects.Pure,
            ResonanceSeed = 7,
            ActiveCoreId = coreId,
            Cores =
            [
                new PlayerCore
                {
                    Id = coreId,
                    CoreIndex = 0,
                    Name = "Primary Core",
                    AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Pure),
                    MadraCurrent = 50f,
                    MadraMax = 100f
                }
            ]
        };

        engine.EnterWorld("conn-travel", character);
        Assert.True(engine.TryTravelToZone(
            "conn-travel",
            SacredValleyZoneCatalog.Ids.BorderSamara,
            out var msg));
        Assert.Contains("Traveled", msg, StringComparison.OrdinalIgnoreCase);

        Assert.True(engine.TryGetCharacterState("conn-travel", out var after));
        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderSamara, after!.ZoneId);

        Assert.False(engine.TryTravelToZone(
            "conn-travel",
            SacredValleyZoneCatalog.Ids.GoldenSword,
            out _));
    }

    [Fact]
    public void PathNetwork_BuildsRoadsSignsTravelersAndWildlife()
    {
        var byZone = SacredValleyPathNetworkCatalog.BuildAllTilesByZone();
        Assert.True(byZone.ContainsKey(SacredValleyZoneCatalog.Ids.Wei));
        Assert.True(byZone.ContainsKey(SacredValleyZoneCatalog.Ids.Li));
        Assert.True(byZone.ContainsKey(SacredValleyZoneCatalog.Ids.Kazan));
        Assert.True(byZone.ContainsKey(SacredValleyZoneCatalog.Ids.Floor));

        // Li south gate approach + continuous corridor tips (~5 chunks).
        Assert.Contains(byZone[SacredValleyZoneCatalog.Ids.Li], t =>
            t.TileX == 0 && t.TileY == -18 && t.TileType == WorldTileTypes.StoneFloor);
        Assert.Contains(byZone[SacredValleyZoneCatalog.Ids.Li], t =>
            t.TileX == 0 && t.TileY == -SacredValleyPathNetworkCatalog.CorridorReach &&
            t.TileType == WorldTileTypes.StoneFloor);
        Assert.Contains(byZone[SacredValleyZoneCatalog.Ids.Kazan], t =>
            t.TileX == 0 && t.TileY == 14 && t.TileType == WorldTileTypes.StoneFloor);
        Assert.Contains(byZone[SacredValleyZoneCatalog.Ids.Kazan], t =>
            t.TileX == SacredValleyPathNetworkCatalog.CorridorReach && t.TileY == 0 &&
            t.TileType == WorldTileTypes.StoneFloor);
        Assert.Contains(byZone[SacredValleyZoneCatalog.Ids.Floor], t =>
            t.TileX == 0 && t.TileY == SacredValleyPathNetworkCatalog.CorridorReach &&
            t.TileType == WorldTileTypes.StoneFloor);
        Assert.Contains(byZone[SacredValleyZoneCatalog.Ids.Wei], t =>
            t.TileX == 0 && t.TileY == -SacredValleyPathNetworkCatalog.CorridorReach &&
            t.TileType == WorldTileTypes.StoneFloor);

        Assert.Contains(SacredValleyPathNetworkCatalog.Signs, s =>
            s.ZoneId == SacredValleyZoneCatalog.Ids.Li && s.TileX == 2 && s.TileY == -15);
        Assert.Contains(SacredValleyPathNetworkCatalog.Signs, s =>
            s.ZoneId == SacredValleyZoneCatalog.Ids.Kazan && s.TileX == 1 && s.TileY == 12);
        Assert.Equal(
            "← Li Clan gate · Valley Floor & Holy Wind →",
            SacredValleyPathNetworkCatalog.TryGetSignText(SacredValleyZoneCatalog.Ids.Li, 2, -15));

        var signs = byZone.Values.SelectMany(t => t).Where(t => t.TileType == WorldTileTypes.Signpost).ToArray();
        Assert.True(signs.Length >= SacredValleyPathNetworkCatalog.Signs.Count);

        var travelers = SacredValleyPathNetworkCatalog.BuildTravelers();
        Assert.Contains(travelers, n => n.Id == SacredValleyPathNetworkCatalog.FloorCourierId);
        Assert.Contains(travelers, n => n.Id == SacredValleyPathNetworkCatalog.LiRiverRunnerId);
        Assert.Contains(travelers, n => n.Id == SacredValleyPathNetworkCatalog.KazanOreHaulerId);
        Assert.Contains(travelers, n => n.OfferedQuestIds.Contains(QuestCatalog.PathTrailBreadId));

        Assert.NotNull(QuestCatalog.Get(QuestCatalog.PathOreParcelId));
        Assert.NotNull(QuestCatalog.Get(QuestCatalog.PathRiverFiberId));

        var wildlife = SacredBeastCatalog.BuildPathNetworkWildlife();
        Assert.Contains(wildlife, n => n.ZoneId == SacredValleyZoneCatalog.Ids.Floor);
        Assert.Contains(wildlife, n => n.ZoneId == SacredValleyZoneCatalog.Ids.BorderVenture);
        var serpent = SacredBeastCatalog.GetByTemplate(SacredBeastCatalog.RoadSerpentTemplate);
        Assert.NotNull(serpent);
        Assert.False(serpent!.CanBeTamed);

        // Wei path tiles stay corridor-thin vs village forest (net care — 1-wide spokes only).
        var weiPath = byZone[SacredValleyZoneCatalog.Ids.Wei];
        var weiVillage = SacredValleyZoneCatalog.BuildWeiVillage();
        Assert.True(weiPath.Count < weiVillage.Count / 2);
        Assert.True(SacredValleyPathNetworkCatalog.Handoffs.Count >= 6);
        Assert.True(SacredValleyPathNetworkCatalog.TryFindHandoff(
            SacredValleyZoneCatalog.Ids.Wei,
            0.4f,
            -SacredValleyPathNetworkCatalog.CorridorReach + 0.2f,
            out var weiHandoff));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, weiHandoff.ToZoneId);
    }

    [Fact]
    public void ContinuousCorridors_WalkingTipHandsOffToConnectedZone()
    {
        var map = new WorldMap();
        var tiles = SacredValleyPathNetworkCatalog.BuildAllTiles()
            .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Wei))
            .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Floor))
            .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Li))
            .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Kazan))
            .ToArray();
        map.LoadTiles(tiles);

        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        var coreId = Guid.NewGuid();
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "RoadWalker",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            ClanId = AffiliationCatalog.Ids.Wei,
            CoreAspect = AuraAspects.Pure,
            ResonanceSeed = 3,
            // Start two tiles inland of the tip so walking south is required.
            X = 0.4f,
            Y = -SacredValleyPathNetworkCatalog.CorridorReach + 2.5f,
            ActiveCoreId = coreId,
            Cores =
            [
                new PlayerCore
                {
                    Id = coreId,
                    CoreIndex = 0,
                    Name = "Primary Core",
                    AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Pure),
                    MadraCurrent = 50f,
                    MadraMax = 100f
                }
            ]
        };

        engine.EnterWorld("conn-road", character);
        Assert.True(engine.SetPlayerInput("conn-road", new MovementInput(0f, -1f)));
        string? zoneAfterWalk = null;
        float arriveY = 0f;
        for (var i = 0; i < 40; i++)
        {
            engine.StepOnce();
            if (engine.TryGetCharacterState("conn-road", out var mid) &&
                mid is not null &&
                !string.Equals(mid.ZoneId, SacredValleyZoneCatalog.Ids.Wei, StringComparison.OrdinalIgnoreCase))
            {
                zoneAfterWalk = mid.ZoneId;
                arriveY = mid.Y;
                engine.SetPlayerInput("conn-road", MovementInput.Zero);
                break;
            }
        }

        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, zoneAfterWalk);
        Assert.True(arriveY > SacredValleyPathNetworkCatalog.CorridorReach - 5f);

        // Li south tip → Floor (place inland of tip, walk south).
        Assert.True(engine.TryTravelToZone(
            "conn-road",
            SacredValleyZoneCatalog.Ids.Li,
            out _,
            requireConnection: true,
            arriveX: 0.4f,
            arriveY: -SacredValleyPathNetworkCatalog.CorridorReach + 2.5f));
        engine.SetPlayerInput("conn-road", MovementInput.Zero);
        for (var i = 0; i < 30; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.SetPlayerInput("conn-road", new MovementInput(0f, -1f)));
        string? zoneAfterLi = null;
        for (var i = 0; i < 40; i++)
        {
            engine.StepOnce();
            if (engine.TryGetCharacterState("conn-road", out var mid) &&
                mid is not null &&
                !string.Equals(mid.ZoneId, SacredValleyZoneCatalog.Ids.Li, StringComparison.OrdinalIgnoreCase))
            {
                zoneAfterLi = mid.ZoneId;
                engine.SetPlayerInput("conn-road", MovementInput.Zero);
                break;
            }
        }

        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, zoneAfterLi);

        // Kazan east tip → Floor.
        Assert.True(engine.TryTravelToZone(
            "conn-road",
            SacredValleyZoneCatalog.Ids.Kazan,
            out _,
            requireConnection: true,
            arriveX: SacredValleyPathNetworkCatalog.CorridorReach - 2.5f,
            arriveY: 0.3f));
        engine.SetPlayerInput("conn-road", MovementInput.Zero);
        for (var i = 0; i < 30; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.SetPlayerInput("conn-road", new MovementInput(1f, 0f)));
        string? zoneAfterKazan = null;
        for (var i = 0; i < 40; i++)
        {
            engine.StepOnce();
            if (engine.TryGetCharacterState("conn-road", out var mid) &&
                mid is not null &&
                !string.Equals(mid.ZoneId, SacredValleyZoneCatalog.Ids.Kazan, StringComparison.OrdinalIgnoreCase))
            {
                zoneAfterKazan = mid.ZoneId;
                engine.SetPlayerInput("conn-road", MovementInput.Zero);
                break;
            }
        }

        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, zoneAfterKazan);
    }

    [Fact]
    public void SeamRemap_WeiFloorAligned_AndLiFloorFlipped()
    {
        Assert.True(SacredValleyPathNetworkCatalog.TryFindHandoff(
            SacredValleyZoneCatalog.Ids.Wei,
            0.2f,
            -SacredValleyPathNetworkCatalog.CorridorReach + 0.1f,
            out var weiToFloor));

        // Arrive maps onto Trigger; one step into Floor (south toward hub) continues south in Wei space.
        SacredValleyPathNetworkCatalog.RemapDestToFrom(weiToFloor, weiToFloor.ArriveX, weiToFloor.ArriveY, out var tipX, out var tipY);
        Assert.Equal(weiToFloor.TriggerX, tipX, 2);
        Assert.Equal(weiToFloor.TriggerY, tipY, 2);
        SacredValleyPathNetworkCatalog.RemapDestToFrom(
            weiToFloor,
            weiToFloor.ArriveX,
            weiToFloor.ArriveY - 1f,
            out var aheadX,
            out var aheadY);
        Assert.Equal(weiToFloor.TriggerX, aheadX, 2);
        Assert.True(aheadY < weiToFloor.TriggerY);

        SacredValleyPathNetworkCatalog.RemapFromToDest(weiToFloor, aheadX, aheadY, out var backX, out var backY);
        Assert.Equal(weiToFloor.ArriveX, backX, 2);
        Assert.Equal(weiToFloor.ArriveY - 1f, backY, 2);

        Assert.True(SacredValleyPathNetworkCatalog.TryFindHandoff(
            SacredValleyZoneCatalog.Ids.Li,
            0.2f,
            -SacredValleyPathNetworkCatalog.CorridorReach + 0.1f,
            out var liToFloor));
        Assert.True(SacredValleyPathNetworkCatalog.TryGetSeamRemapScales(liToFloor, out var sx, out var sy));
        Assert.Equal(1, sx);
        Assert.Equal(-1, sy); // Li south ↔ Floor south flips along Y

        SacredValleyPathNetworkCatalog.RemapDestToFrom(
            liToFloor,
            liToFloor.ArriveX,
            liToFloor.ArriveY + 1f, // into Floor toward hub
            out var liAheadX,
            out var liAheadY);
        Assert.Equal(liToFloor.TriggerX, liAheadX, 2);
        Assert.True(liAheadY < liToFloor.TriggerY); // still continues outward (south) from Li tip
    }

    [Fact]
    public void SoftSeamTransfer_StreamsDestinationWithReplaceFalse()
    {
        var map = new WorldMap();
        map.LoadTiles(
            SacredValleyPathNetworkCatalog.BuildAllTiles()
                .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Wei))
                .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Floor))
                .ToArray());

        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        var coreId = Guid.NewGuid();
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SeamWalker",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            ClanId = AffiliationCatalog.Ids.Wei,
            CoreAspect = AuraAspects.Pure,
            ResonanceSeed = 7,
            X = 0.4f,
            Y = -SacredValleyPathNetworkCatalog.CorridorReach + 2.5f,
            ActiveCoreId = coreId,
            Cores =
            [
                new PlayerCore
                {
                    Id = coreId,
                    CoreIndex = 0,
                    Name = "Primary Core",
                    AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Pure),
                    MadraCurrent = 50f,
                    MadraMax = 100f
                }
            ]
        };

        engine.EnterWorld("conn-seam", character);
        Assert.True(engine.SetPlayerInput("conn-seam", new MovementInput(0f, -1f)));
        for (var i = 0; i < 40; i++)
        {
            engine.StepOnce();
            if (engine.TryGetCharacterState("conn-seam", out var mid) &&
                mid is not null &&
                string.Equals(mid.ZoneId, SacredValleyZoneCatalog.Ids.Floor, StringComparison.OrdinalIgnoreCase))
            {
                engine.SetPlayerInput("conn-seam", MovementInput.Zero);
                break;
            }
        }

        Assert.True(engine.TryGetCharacterState("conn-seam", out var after));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, after!.ZoneId);

        var snaps = engine.BuildWorldSnapshotsForAllPlayers();
        var hot = Assert.Single(snaps, s => s.ConnectionId == "conn-seam" && s.Snapshot.TileStream is not null);
        Assert.False(hot.Snapshot.TileStream!.Replace);

        // Hub-style travel still forces a hard replace on the next geometry open.
        Assert.True(engine.TryTravelToZone(
            "conn-seam",
            SacredValleyZoneCatalog.Ids.Wei,
            out _,
            requireConnection: true,
            arriveX: 0f,
            arriveY: 0f));
        var hard = engine.BuildWorldSnapshotForConnection("conn-seam");
        Assert.NotNull(hard);
        Assert.NotNull(hard!.TileStream);
        Assert.True(hard.TileStream!.Replace);
    }

    [Fact]
    public void SeamProximity_FindsTipApproachAndGhostPrefetchRuns()
    {
        Assert.True(SacredValleyPathNetworkCatalog.TryFindNearbySeamHandoff(
            SacredValleyZoneCatalog.Ids.Wei,
            0.2f,
            -SacredValleyPathNetworkCatalog.CorridorReach + 10f,
            out var near));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, near.ToZoneId);

        Assert.False(SacredValleyPathNetworkCatalog.TryFindNearbySeamHandoff(
            SacredValleyZoneCatalog.Ids.Wei,
            0.2f,
            -10f,
            out _));

        var map = new WorldMap();
        map.LoadTiles(
            SacredValleyPathNetworkCatalog.BuildAllTiles()
                .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Wei))
                .Concat(SacredValleyZoneCatalog.BuildZoneTiles(SacredValleyZoneCatalog.Ids.Floor))
                .ToArray());

        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        var coreId = Guid.NewGuid();
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "GhostSeam",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            ClanId = AffiliationCatalog.Ids.Wei,
            CoreAspect = AuraAspects.Pure,
            ResonanceSeed = 9,
            X = 0.3f,
            Y = -SacredValleyPathNetworkCatalog.CorridorReach + 8f,
            ActiveCoreId = coreId,
            Cores =
            [
                new PlayerCore
                {
                    Id = coreId,
                    CoreIndex = 0,
                    Name = "Primary Core",
                    AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Pure),
                    MadraCurrent = 50f,
                    MadraMax = 100f
                }
            ]
        };

        engine.EnterWorld("conn-ghost", character);

        // First open establishes neighborhood geometry (full stream); drain drips.
        _ = engine.BuildWorldSnapshotsForAllPlayers();
        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
            var batch = engine.BuildWorldSnapshotsForAllPlayers();
            if (batch.Count == 0)
            {
                continue;
            }

            // After the neighborhood stream finishes, seam ghosts arrive as dirty patches (no TileStream).
            var ghostPacket = batch.FirstOrDefault(s =>
                s.ConnectionId == "conn-ghost" &&
                s.Snapshot.TileStream is null &&
                s.Snapshot.WorldTiles is { Count: > 0 });
            var ghostTiles = ghostPacket.Snapshot?.WorldTiles;
            if (ghostTiles is not null &&
                ghostTiles.Any(t => t.TileY < -SacredValleyPathNetworkCatalog.CorridorReach))
            {
                Assert.Contains(
                    ghostTiles,
                    t => t.TileY < -SacredValleyPathNetworkCatalog.CorridorReach &&
                         t.TileType == WorldTileTypes.StoneFloor);
                return;
            }
        }

        Assert.Fail("Expected remapped destination-mouth ghost tiles past the Wei south tip.");
    }
}
