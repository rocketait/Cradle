using Game.Core.Models;
using Game.Core.Spatial;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class SpellPlacementTests
{
    [Fact]
    public void ResolveWorldZ_LiftsRequestedZOntoTerrainPlusClearance()
    {
        const float terrainZ = 2.4f;
        var lifted = SpellPlacement.ResolveWorldZ(terrainZ, requestedZ: 0f);
        Assert.Equal(terrainZ + SpellPlacement.GroundClearance, lifted, 3);

        // Already above terrain stays put.
        Assert.Equal(4f, SpellPlacement.ResolveWorldZ(terrainZ, requestedZ: 4f), 3);

        // Exactly at clearance stays at clearance.
        Assert.Equal(
            terrainZ + SpellPlacement.GroundClearance,
            SpellPlacement.ResolveWorldZ(terrainZ, terrainZ + SpellPlacement.GroundClearance),
            3);
    }

    [Fact]
    public void ForgerOrb_SpawnUsesTerrainClearanceNotBuriedCasterZ()
    {
        var map = new WorldMap();
        var engine = new TickEngine(tickRatePerSecond: 10, worldMap: map);

        // Place the caster on a hillside so spawn sampling must clear elevated terrain.
        const float hillX = 18.5f;
        const float hillY = 12.5f;
        var hillZ = map.GetTerrainHeight("StartingValley_Center", hillX, hillY);
        Assert.True(hillZ > 0.15f, $"Expected natural hill under ({hillX},{hillY}), got {hillZ}");

        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SpellHeightCaster",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = hillX,
            Y = hillY,
            Z = 0f, // intentionally buried — old forger path used this raw Z
            Health = 100f,
            MaxHealth = 100f,
            CoreAspect = AuraAspects.Wind,
            MadraCurrent = 120f,
            MadraMax = 120f,
            ResonanceSeed = 11
        };
        var core = caster.EnsureActiveCore();
        core.MadraCurrent = 120f;
        core.MadraMax = 120f;
        core.AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Wind);
        caster.SyncMirrorsFromActiveCore();
        caster.Techniques.Add(new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CharacterId = caster.Id,
            CoreId = core.Id,
            SlotIndex = 0,
            Name = "Cyclone Orb",
            TechniqueType = TechniqueTypes.Forger,
            Aspect = AuraAspects.Wind,
            ForgerShape = ForgerShapes.Orb,
            MadraCost = 8f,
            StrainCost = 4f,
            PowerMultiplier = 1f,
            BindingMastery = 40f
        });

        engine.EnterWorld("conn-spell-z", caster);
        engine.SetPlayerInput(
            "conn-spell-z",
            new MovementInput(0f, 0f, FacingX: 1f, FacingY: 0f, HasFacing: true));

        Assert.True(engine.TryCastTechnique("conn-spell-z", caster.Techniques[0].Id, out var msg), msg);
        var snap = engine.BuildWorldSnapshotForConnection("conn-spell-z");
        Assert.NotNull(snap?.ForgedConstructs);
        var construct = Assert.Single(snap!.ForgedConstructs!);

        var spawnTerrain = map.GetTerrainHeight(caster.ZoneId, construct.X, construct.Y);
        var expectedMin = spawnTerrain + SpellPlacement.GroundClearance - 0.05f;
        Assert.True(
            construct.Z >= expectedMin,
            $"Orb Z {construct.Z} should sit at/above terrain {spawnTerrain} + clearance (min {expectedMin}). Msg={msg}");
    }
}
