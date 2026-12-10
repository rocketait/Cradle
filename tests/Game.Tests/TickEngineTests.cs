using Game.Core.Models;
using Game.Core.Simulation;
using Game.Core.Spatial;
using Xunit;

namespace Game.Tests;

public sealed class TickEngineTests
{
    [Fact]
    public void StepOnce_AdvancesCurrentTickDeterministically()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);

        Assert.Equal(0, engine.CurrentTick);
        Assert.Equal(1, engine.StepOnce());
        Assert.Equal(2, engine.StepOnce());
        Assert.Equal(2, engine.CurrentTick);
    }

    [Fact]
    public async Task RunAsync_AdvancesTicksUsingPeriodicTimer()
    {
        var engine = new TickEngine(tickRatePerSecond: 60);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(120));

        await engine.RunAsync(cts.Token);

        Assert.True(engine.CurrentTick > 0, "Expected TickEngine to advance at least one tick.");
    }

    [Fact]
    public void SetTickRate_UpdatesRateAndKeepsMovementSpeedInvariant()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.SetTickRate(30);

        Assert.Equal(30, engine.TickRatePerSecond);
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.SetTickRate(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.SetTickRate(61));

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SpeedCheck",
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-speed", character);
        engine.SetPlayerInput("conn-speed", new MovementInput(1f, 0f));

        // 30 ticks at 30 tps = exactly 1 second -> Foundation BaseMoveSpeed (5.5 units/sec).
        for (var i = 0; i < 30; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-speed", out var moved));
        Assert.NotNull(moved);
        Assert.InRange(moved!.X, 5.45f, 5.55f);
    }

    [Fact]
    public void EnterWorld_And_LeaveWorld_TrackActiveSessionsCleanly()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Lindon",
            Stage = "Foundation",
            ZoneId = "StartingValley_Center"
        };

        var entered = engine.EnterWorld("conn-1", character);

        Assert.Equal(1, engine.ActivePlayerCount);
        Assert.Equal("Lindon", entered.CharacterName);
        Assert.True(engine.TryGetSession("conn-1", out var active));
        Assert.NotNull(active);

        var snapshot = engine.CreateStatusSnapshot(databaseConnected: true);
        Assert.Equal(1, snapshot.ActivePlayerCount);
        Assert.Equal(20, snapshot.TickRate);
        Assert.True(snapshot.DatabaseConnected);

        var removed = engine.LeaveWorld("conn-1", out var departed);

        Assert.True(removed);
        Assert.NotNull(departed);
        Assert.Equal(character.Id, departed!.CharacterId);
        Assert.Equal(0, engine.ActivePlayerCount);
    }

    [Fact]
    public void SetPlayerInput_And_StepOnce_MovesAuthoritativelyAndClampsSpeedExploits()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Lindon",
            Stage = "Foundation",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f
        };

        engine.EnterWorld("conn-1", character);

        // Attempt a speed exploit by sending an oversized vector; server must clamp to unit length.
        Assert.True(engine.SetPlayerInput("conn-1", new MovementInput(100f, 0f)));

        // Advance exactly 1 second (20 ticks at 20 tps). Foundation BaseMoveSpeed = 5.5 units/sec.
        for (var i = 0; i < 20; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-1", out var moved));
        Assert.NotNull(moved);
        Assert.InRange(moved!.X, 5.45f, 5.55f);
        Assert.InRange(moved.Y, -0.01f, 0.01f);

        // Dirty movement queue returns the moved character once, then clears.
        var dirty = engine.DrainDirtyCharacters();
        Assert.Single(dirty);
        Assert.InRange(dirty[0].X, 5.45f, 5.55f);
        Assert.Empty(engine.DrainDirtyCharacters());

        // Leaving world returns the latest authoritative coordinates for final SQL flush.
        Assert.True(engine.LeaveWorld("conn-1", out _, out var finalState));
        Assert.NotNull(finalState);
        Assert.InRange(finalState!.X, 5.45f, 5.55f);
    }

    [Fact]
    public void BuildWorldSnapshot_FiltersEntitiesBy3x3ChunkNeighborhood()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);

        var playerA = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PlayerA",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f // Chunk (0, 0)
        };
        var playerB = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PlayerB",
            ZoneId = "StartingValley_Center",
            X = ChunkCoord.ChunkSize + 1f,
            Y = 0f // Chunk (1, 0) — neighbor of (0, 0)
        };
        var playerC = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PlayerC",
            ZoneId = "StartingValley_Center",
            X = ChunkCoord.ChunkSize * 2f + 2f,
            Y = 0f // Chunk (2, 0) — outside 3x3 of (0, 0)
        };

        engine.EnterWorld("conn-a", playerA);
        engine.EnterWorld("conn-b", playerB);
        engine.EnterWorld("conn-c", playerC);

        // From Chunk (0, 0), PlayerA sees self + PlayerB, but NOT PlayerC.
        var initialSnapshot = engine.BuildWorldSnapshotForConnection("conn-a");
        Assert.NotNull(initialSnapshot);
        Assert.Equal(0, initialSnapshot!.ChunkX);
        Assert.Contains(initialSnapshot.Entities, e => e.CharacterId == playerA.Id);
        Assert.Contains(initialSnapshot.Entities, e => e.CharacterId == playerB.Id);
        Assert.DoesNotContain(initialSnapshot.Entities, e => e.CharacterId == playerC.Id);

        // Move PlayerA east across the chunk boundary into Chunk (1, 0) (~3 seconds -> 16.5 units).
        engine.SetPlayerInput("conn-a", new MovementInput(1f, 0f));
        for (var i = 0; i < 65; i++)
        {
            engine.StepOnce();
        }

        // Now in Chunk (1, 0), PlayerC in Chunk (2, 0) enters PlayerA's 3x3 neighborhood.
        var afterCrossing = engine.BuildWorldSnapshotForConnection("conn-a");
        Assert.NotNull(afterCrossing);
        Assert.Equal(1, afterCrossing!.ChunkX);
        Assert.Contains(afterCrossing.Entities, e => e.CharacterId == playerC.Id);
    }

    [Fact]
    public void SensoryGating_StripsVitalAuraForFoundation_AndIncludesForCopper()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var foundationChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundationViewer",
            Stage = "Foundation",
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f // Pure Aura spring
        };

        var copperChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperViewer",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-f", foundationChar);
        engine.EnterWorld("conn-c", copperChar);
        engine.StepOnce();

        var foundationSnap = engine.BuildWorldSnapshotForConnection("conn-f");
        Assert.NotNull(foundationSnap);
        Assert.Null(foundationSnap!.AuraCells);
        Assert.NotNull(foundationSnap.SelfCore);
        Assert.Null(foundationSnap.SelfCore!.PerceivedAmbientAspect);

        var copperSnap = engine.BuildWorldSnapshotForConnection("conn-c");
        Assert.NotNull(copperSnap);
        Assert.NotNull(copperSnap!.AuraCells);
        Assert.NotEmpty(copperSnap.AuraCells!);
        Assert.Equal(AuraAspects.Pure, copperSnap.SelfCore!.PerceivedAmbientAspect);
        Assert.Equal("Harmonious", copperSnap.SelfCore.AuraResonanceStatus);
    }

    [Fact]
    public void Cycling_OverfillsCoreToGrowCapacity_AndOppositeAuraIsRejected()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // 1. Pure core cycling in Pure Aura spring at 100% fullness overfills and expands MadraMax.
        var pureChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureCycler",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 100f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-pure", pureChar);
        Assert.True(engine.SetCoreAction("conn-pure", CoreAction.Cycle));

        for (var i = 0; i < 60; i++) // 2 seconds at 30 tps
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-pure", out var grown));
        Assert.NotNull(grown);
        Assert.True(grown!.MadraCurrent > 100f, "Expected cycling past 100% to overfill the core.");
        Assert.True(grown.MadraMax > 100f, "Expected overfilling to permanently expand MadraMax.");

        // 2. Fire core cycling inside the Water pocket (opposites!) is rejected: 0% shift & Madra Burn.
        var opposedChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "OpposedCycler",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 40f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = -8f,
            Y = -10f // Water pocket (opposite of Fire)
        };

        engine.EnterWorld("conn-opposed", opposedChar);
        Assert.True(engine.SetCoreAction("conn-opposed", CoreAction.Cycle));

        for (var i = 0; i < 90; i++) // 3s at 38 heat/sec -> hits 100% and burns
        {
            engine.StepOnce();
        }

        var burnSnap = engine.BuildWorldSnapshotForConnection("conn-opposed");
        Assert.NotNull(burnSnap?.SelfCore);
        Assert.Equal("Opposed", burnSnap!.SelfCore!.AuraResonanceStatus);
        Assert.True(burnSnap.SelfCore.IsBurned, "Expected opposite aura cycling to trigger Madra Burn.");
        Assert.Equal(AuraAspects.Fire, burnSnap.SelfCore.CoreAspect);
        Assert.Equal(0f, burnSnap.SelfCore.AttunementProgress);
    }

    [Fact]
    public void Cycling_ShiftsAffinityFasterFromPure_ThanFromAspectedCore()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var pureChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureShifter",
            CoreAspect = AuraAspects.Pure,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f // Fire pocket
        };

        var swordChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SwordShifter",
            CoreAspect = AuraAspects.Sword,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f // Fire pocket (compatible with Sword, but slower than Pure)
        };

        engine.EnterWorld("conn-p", pureChar);
        engine.EnterWorld("conn-s", swordChar);
        engine.SetCoreAction("conn-p", CoreAction.Cycle);
        engine.SetCoreAction("conn-s", CoreAction.Cycle);

        // Step 2 seconds (60 ticks): Pure should progress much faster than Sword.
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-p", out var pureMid));
        Assert.True(engine.TryGetCharacterState("conn-s", out var swordMid));
        Assert.Equal(AuraAspects.Fire, pureMid!.AttunementAspect);
        Assert.Equal(AuraAspects.Fire, swordMid!.AttunementAspect);
        Assert.True(
            pureMid.AttunementProgress > swordMid.AttunementProgress * 2f,
            "Expected Pure -> Fire to shift significantly faster than Sword -> Fire.");

        // Continue cycling (cooling briefly between bursts) until Pure completes shift to Fire.
        for (var burst = 0; burst < 4; burst++)
        {
            engine.SetCoreAction("conn-p", CoreAction.None);
            for (var cool = 0; cool < 60; cool++) engine.StepOnce();
            engine.SetCoreAction("conn-p", CoreAction.Cycle);
            for (var cyc = 0; cyc < 75; cyc++) engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-p", out var shifted));
        Assert.Equal(AuraAspects.Fire, shifted!.CoreAspect);
        Assert.Equal(0f, shifted.AttunementProgress);
    }

    [Fact]
    public void PassiveCoreRegen_TricklesUpToMadraMaxWithoutOverfilling()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "RegenCheck",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 50f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-regen", character);

        // Idle for 2 seconds -> passive regen trickles upward.
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-regen", out var afterIdle));
        Assert.True(afterIdle!.MadraCurrent > 53f, "Expected passive core Madra trickle regen.");
        Assert.True(afterIdle.MadraCurrent <= 100f, "Passive regen must never overfill past MadraMax.");
    }

    [Fact]
    public void CastStriker_SpendsMadra_SpawnsAspectStyledEffect_AndBroadcastsToNearbyPlayers()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FireCaster",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 60f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f
        };

        var observer = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Observer",
            ZoneId = "StartingValley_Center",
            X = 3f,
            Y = 0f
        };

        engine.EnterWorld("conn-cast", caster);
        engine.EnterWorld("conn-obs", observer);

        Assert.True(engine.TryCastStriker("conn-cast", out var effect, out _));
        Assert.NotNull(effect);
        Assert.Equal(AuraAspects.Fire, effect!.Aspect);
        Assert.Equal("Flame", effect.Style);

        // Cooldown prevents immediate double-cast.
        Assert.False(engine.TryCastStriker("conn-cast", out _, out _));

        // Verify Madra was deducted and nearby observer receives the live Striker effect.
        Assert.True(engine.TryGetCharacterState("conn-cast", out var afterCast));
        Assert.Equal(60f - TickEngine.StrikerMadraCost, afterCast!.MadraCurrent, 1);

        var obsSnap = engine.BuildWorldSnapshotForConnection("conn-obs");
        Assert.NotNull(obsSnap?.ActiveEffects);
        Assert.Contains(obsSnap!.ActiveEffects!, e => e.EffectId == effect.EffectId && e.Style == "Flame");
    }

    [Fact]
    public void Focus_BuildsCoreDensity_AndBreakthroughUnlocksCopperSight()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BreakthroughTester",
            Stage = "Foundation",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 110f,
            MadraMax = 100f,
            CoreDensity = 92f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-bt", character);
        Assert.True(engine.SetCoreAction("conn-bt", CoreAction.Focus));

        for (var i = 0; i < 30; i++) // 1 second of compression -> +11–14% density -> reaches 100%
        {
            engine.StepOnce();
        }

        var readySnap = engine.BuildWorldSnapshotForConnection("conn-bt");
        Assert.NotNull(readySnap?.SelfCore);
        Assert.Equal(100f, readySnap!.SelfCore!.CoreDensity);
        Assert.True(readySnap.SelfCore.CanBreakthrough);
        Assert.True(readySnap.SelfCore.MadraCurrent < 110f, "Expected Focus to consume stored Madra.");
        Assert.Null(readySnap.AuraCells);

        Assert.True(engine.TryBreakthrough("conn-bt", out var copper, out _));
        Assert.NotNull(copper);
        Assert.Equal("Copper", copper!.Stage);
        Assert.Equal(0f, copper.CoreDensity);
        Assert.Equal(130f, copper.MadraMax);

        var copperSnap = engine.BuildWorldSnapshotForConnection("conn-bt");
        Assert.NotNull(copperSnap?.AuraCells);
        Assert.NotEmpty(copperSnap!.AuraCells!);
    }
}
