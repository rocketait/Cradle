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
    public void Overcharge_PersistsWithoutDecay_WhenIdle()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "OverchargeKeeper",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 120f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-oc", character);

        // Idle for 3 seconds (90 ticks): overcharge must NOT decay back down to 100.
        for (var i = 0; i < 90; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-oc", out var afterIdle));
        Assert.Equal(120f, afterIdle!.MadraCurrent, 1);
    }

    [Fact]
    public void ChannelStrain_ScalesGentlyBelowHalf_AndSteeplyWhenOverchargingOrFocusing()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var lowCore = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "LowCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 15f, // < 50% full
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        var overCore = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "OverCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 105f, // overcharging
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        var focusCore = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FocusCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 80f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-low", lowCore);
        engine.EnterWorld("conn-over", overCore);
        engine.EnterWorld("conn-focus", focusCore);

        engine.SetCoreAction("conn-low", CoreAction.Cycle);
        engine.SetCoreAction("conn-over", CoreAction.Cycle);
        engine.SetCoreAction("conn-focus", CoreAction.Focus);

        for (var i = 0; i < 30; i++) // 1 second
        {
            engine.StepOnce();
        }

        var lowSnap = engine.BuildWorldSnapshotForConnection("conn-low")!.SelfCore!;
        var overSnap = engine.BuildWorldSnapshotForConnection("conn-over")!.SelfCore!;
        var focusSnap = engine.BuildWorldSnapshotForConnection("conn-focus")!.SelfCore!;

        Assert.True(lowSnap.ChannelStrain < 10f, $"Expected gentle strain below 50% full, got {lowSnap.ChannelStrain}");
        Assert.True(overSnap.ChannelStrain > lowSnap.ChannelStrain * 3f, "Expected overcharging strain to climb much faster.");
        Assert.True(focusSnap.ChannelStrain > lowSnap.ChannelStrain * 3f, "Expected focusing strain to climb much faster.");
    }

    [Fact]
    public void NegativeMadra_AllowedViaStriker_ExpandsCoreAndAppliesHighestStrain()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "DeficitTester",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 5f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-def", character);

        // Casting Striker (cost 18) from 5 Madra succeeds -> pushes Madra to -13 at severest Channel Strain (+48)
        // and stretches MadraMax slightly while accumulating UnderchargeFatigue.
        Assert.True(engine.TryCastStriker("conn-def", out _, out _));

        var afterCast = engine.BuildWorldSnapshotForConnection("conn-def")!.SelfCore!;
        Assert.True(afterCast.MadraCurrent < 0f, "Expected Striker cast to push Madra negative.");
        Assert.True(afterCast.ChannelStrain >= 45f, $"Expected severest Channel Strain on deficit cast, got {afterCast.ChannelStrain}");
        Assert.True(afterCast.MadraMax > 100f, "Expected negative Madra plunge to expand MadraMax.");
        Assert.True(afterCast.UnderchargeGrowthEfficiency < 100f, "Expected undercharge fatigue to accumulate.");
        Assert.False(afterCast.CanFocus, "Cannot Focus while Madra is negative.");

        // Second cast from -13 would drop below -25 floor -> must be rejected.
        for (var i = 0; i < 25; i++) engine.StepOnce();
        Assert.False(engine.TryCastStriker("conn-def", out _, out _));
    }

    [Fact]
    public void Focus_BlockedWhenMadraNegativeOrZero_AndStopsAtZero()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var negChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "NegativeCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = -5f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        var tinyChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "TinyPositiveCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 6f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-neg", negChar);
        engine.EnterWorld("conn-tiny", tinyChar);

        // Starting Focus with negative Madra is rejected immediately.
        Assert.False(engine.SetCoreAction("conn-neg", CoreAction.Focus));

        // Focusing from small positive Madra compresses until 0, then automatically stops without going negative.
        Assert.True(engine.SetCoreAction("conn-tiny", CoreAction.Focus));
        for (var i = 0; i < 45; i++) // 1.5 seconds (more than enough to drain 6 Madra)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-tiny", out var drained));
        Assert.True(drained!.MadraCurrent >= 0f, $"Focus must never push Madra negative, got {drained.MadraCurrent}");
        Assert.True(drained.CoreDensity > 0f, "Expected Focus to gain CoreDensity before hitting zero.");
        var tinySnap = engine.BuildWorldSnapshotForConnection("conn-tiny")!.SelfCore!;
        Assert.Equal("None", tinySnap.ActiveAction);
    }

    [Fact]
    public void AffinityShift_TakesLongerAtHigherStageAndHigherCoreDensity()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var foundationFresh = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundFresh",
            Stage = "Foundation",
            CoreAspect = AuraAspects.Pure,
            CoreDensity = 0f,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f // Fire pocket
        };

        var foundationDense = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundDense",
            Stage = "Foundation",
            CoreAspect = AuraAspects.Pure,
            CoreDensity = 80f,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f
        };

        var copperMid = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperMid",
            Stage = "Copper",
            CoreAspect = AuraAspects.Pure,
            CoreDensity = 160f,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f
        };

        engine.EnterWorld("conn-ff", foundationFresh);
        engine.EnterWorld("conn-fd", foundationDense);
        engine.EnterWorld("conn-cf", copperMid);

        engine.SetCoreAction("conn-ff", CoreAction.Cycle);
        engine.SetCoreAction("conn-fd", CoreAction.Cycle);
        engine.SetCoreAction("conn-cf", CoreAction.Cycle);

        for (var i = 0; i < 60; i++) // 2 seconds
        {
            engine.StepOnce();
        }

        engine.TryGetCharacterState("conn-ff", out var ff);
        engine.TryGetCharacterState("conn-fd", out var fd);
        engine.TryGetCharacterState("conn-cf", out var cf);

        Assert.True(ff!.AttunementProgress > fd!.AttunementProgress * 1.8f,
            $"Expected denser Foundation core ({fd.AttunementProgress}) to shift slower than fresh core ({ff.AttunementProgress}).");
        Assert.True(fd.AttunementProgress > cf!.AttunementProgress * 1.3f,
            $"Expected Copper core at 160 density ({cf.AttunementProgress}) to shift slower than Foundation at 80 ({fd.AttunementProgress}).");
    }

    [Fact]
    public void CoreSwingGrowth_HasDiminishingReturns_AndResetsAcrossCustomThreshold()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Custom per-character swing threshold at 60% (not hardcoded 50%).
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SwingTester",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 105f,
            MadraMax = 100f,
            CoreSwingThreshold = 0.60f,
            ChannelStrainMultiplier = 0.1f, // keep strain low while observing multi-second overcharge fatigue
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-swing", character);
        engine.SetCoreAction("conn-swing", CoreAction.Cycle);

        // Measure first 1s of overcharge growth vs third 1s of sustained overcharge growth.
        var startMax = 100f;
        for (var i = 0; i < 30; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-swing", out var after1s);
        var firstSecondGain = after1s!.MadraMax - startMax;

        for (var i = 0; i < 60; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-swing", out var after3s);
        var prevMax = after3s!.MadraMax;

        for (var i = 0; i < 30; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-swing", out var after4s);
        var fourthSecondGain = after4s!.MadraMax - prevMax;

        Assert.True(firstSecondGain > 0f, "Expected initial overcharge growth.");
        Assert.True(after4s.OverchargeFatigue > 0.3f, "Expected overcharge fatigue to accumulate.");
        Assert.True(fourthSecondGain < firstSecondGain * 0.65f,
            $"Expected diminishing returns while staying overcharged (1st sec: {firstSecondGain}, 4th sec: {fourthSecondGain}).");

        // Now spend Madra via Focus/Striker down to 65% (still ABOVE custom 60% threshold): fatigue must NOT reset yet.
        engine.SetCoreAction("conn-swing", CoreAction.Focus);
        for (var i = 0; i < 150; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-swing", out var check);
            if (check!.MadraCurrent <= check.MadraMax * 0.68f) break;
        }
        engine.TryGetCharacterState("conn-swing", out var aboveThreshold);
        Assert.True(aboveThreshold!.MadraCurrent > aboveThreshold.MadraMax * 0.60f);
        Assert.True(aboveThreshold.OverchargeFatigue > 0.3f, "Fatigue must stay active above custom 60% threshold.");

        // Drop below custom 60% threshold: OverchargeFatigue must immediately reset to 0!
        for (var i = 0; i < 150; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-swing", out var check);
            if (check!.MadraCurrent < check.MadraMax * 0.55f) break;
        }
        engine.TryGetCharacterState("conn-swing", out var belowThreshold);
        Assert.True(belowThreshold!.MadraCurrent < belowThreshold.MadraMax * 0.60f);
        Assert.Equal(0f, belowThreshold.OverchargeFatigue);

        // Next test UnderchargeFatigue reset when swinging back ABOVE custom 60% threshold.
        var underChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "UnderSwingTester",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 5f,
            MadraMax = 100f,
            CoreSwingThreshold = 0.60f,
            CycleEfficiencyMultiplier = 3.0f,
            ChannelStrainMultiplier = 0.1f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };
        engine.EnterWorld("conn-uswing", underChar);
        Assert.True(engine.TryCastStriker("conn-uswing", out _, out _)); // drops to -13, sets UnderchargeFatigue > 0
        engine.TryGetCharacterState("conn-uswing", out var afterDeficit);
        Assert.True(afterDeficit!.UnderchargeFatigue > 0f);

        // Cycle back up past 60% threshold -> UnderchargeFatigue resets to 0.
        engine.SetCoreAction("conn-uswing", CoreAction.Cycle);
        for (var i = 0; i < 120; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-uswing", out var check);
            if (check!.MadraCurrent > check.MadraMax * 0.62f) break;
        }
        engine.TryGetCharacterState("conn-uswing", out var recovered);
        Assert.True(recovered!.MadraCurrent > recovered.MadraMax * 0.60f);
        Assert.Equal(0f, recovered.UnderchargeFatigue);
    }

    [Fact]
    public void PerCharacterCultivationStats_ModulateRegenStrainAndGrowth()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var baseline = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BaselineArtist",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 40f,
            MadraMax = 100f,
            MadraRegenRate = 1.4f,
            ChannelStrainMultiplier = 1.0f,
            CoreGrowthMultiplier = 1.0f,
            ZoneId = "StartingValley_Center"
        };

        var gifted = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "GiftedArtist",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 40f,
            MadraMax = 100f,
            MadraRegenRate = 4.2f,          // 3x passive regen
            ChannelStrainMultiplier = 0.5f, // half channel strain
            CoreGrowthMultiplier = 2.0f,    // 2x core pool growth
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-base", baseline);
        engine.EnterWorld("conn-gift", gifted);

        // 1. Passive regen check over 1 second idle.
        for (var i = 0; i < 30; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-base", out var baseAfterRegen);
        engine.TryGetCharacterState("conn-gift", out var giftAfterRegen);

        var baseRegen = baseAfterRegen!.MadraCurrent - 40f;
        var giftRegen = giftAfterRegen!.MadraCurrent - 40f;
        Assert.True(giftRegen > baseRegen * 2.1f,
            $"Expected higher MadraRegenRate to markedly boost passive regen (base={baseRegen}, gift={giftRegen}).");

        // 2. Strain multiplier check via Focus for 1 second.
        engine.SetCoreAction("conn-base", CoreAction.Focus);
        engine.SetCoreAction("conn-gift", CoreAction.Focus);
        for (var i = 0; i < 30; i++) engine.StepOnce();

        engine.TryGetCharacterState("conn-base", out var baseAfterFocus);
        engine.TryGetCharacterState("conn-gift", out var giftAfterFocus);
        Assert.InRange(giftAfterFocus!.ChannelHeat / baseAfterFocus!.ChannelHeat, 0.45f, 0.55f);

        // 3. CoreGrowthMultiplier check via deficit Striker burst.
        var baseGrower = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BaseGrower",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 5f,
            MadraMax = 100f,
            CoreGrowthMultiplier = 1.0f,
            ZoneId = "StartingValley_Center"
        };
        var fastGrower = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FastGrower",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 5f,
            MadraMax = 100f,
            CoreGrowthMultiplier = 2.0f,
            ZoneId = "StartingValley_Center"
        };
        engine.EnterWorld("conn-bg", baseGrower);
        engine.EnterWorld("conn-fg", fastGrower);
        Assert.True(engine.TryCastStriker("conn-bg", out _, out _));
        Assert.True(engine.TryCastStriker("conn-fg", out _, out _));
        engine.TryGetCharacterState("conn-bg", out var bgState);
        engine.TryGetCharacterState("conn-fg", out var fgState);
        Assert.InRange((fgState!.MadraMax - 100f) / (bgState!.MadraMax - 100f), 1.95f, 2.05f);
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
        // CoreDensity is continuous across stages (Copper starts at the 100 breakpoint; HUD shows 0% stage progress).
        Assert.Equal(CoreDensityScale.CopperBreakpoint, copper.CoreDensity);
        Assert.Equal(130f, copper.MadraMax);

        var copperSnap = engine.BuildWorldSnapshotForConnection("conn-bt");
        Assert.NotNull(copperSnap?.AuraCells);
        Assert.NotEmpty(copperSnap!.AuraCells!);
        Assert.Equal(100f, copperSnap.SelfCore!.CoreDensity);
        Assert.Equal(0f, copperSnap.SelfCore.CoreDensityStagePercent);

        // Focusing as Copper advances continuous CoreDensity into the 100..200 bracket.
        Assert.True(engine.SetCoreAction("conn-bt", CoreAction.Focus));
        for (var i = 0; i < 30; i++) engine.StepOnce();
        var copperAfterFocus = engine.BuildWorldSnapshotForConnection("conn-bt")!.SelfCore!;
        Assert.True(copperAfterFocus.CoreDensity > 105f);
        Assert.True(copperAfterFocus.CoreDensityStagePercent > 5f);
    }

    [Fact]
    public void Cycling_ConsumesLocalAuraAmount_UntilCellIsDepleted()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Spawn a small finite Pure aura pocket at an empty coordinate.
        var spawned = engine.SpawnAdminAuraField(
            "StartingValley_Center",
            x: 62f,
            y: 62f,
            aspect: AuraAspects.Pure,
            radius: 2f,
            amountPerCell: 20f,
            density: 1.0f);
        Assert.True(spawned.CellsInfused >= 1);

        var before = engine.SampleAuraAt("StartingValley_Center", 62f, 62f);
        Assert.Equal(AuraAspects.Pure, before.Aspect);
        Assert.InRange(before.Amount, 19.5f, 20.5f);

        var cycler = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "AuraDrainer",
            Stage = "Copper",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 10f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 62f,
            Y = 62f
        };

        engine.EnterWorld("conn-drain", cycler);
        engine.SetCoreAction("conn-drain", CoreAction.Cycle);

        // Cycle for 2 seconds (requests ~28 aura -> fully exhausts the 20-unit pocket).
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        var after = engine.SampleAuraAt("StartingValley_Center", 62f, 62f);
        Assert.Equal(0f, after.Amount);
        Assert.Equal(0f, after.Density);

        // Step one more tick so HUD resonance reflects the drained cell.
        engine.StepOnce();
        var snap = engine.BuildWorldSnapshotForConnection("conn-drain")!.SelfCore!;
        Assert.Equal("Depleted", snap.AuraResonanceStatus);
        Assert.Equal(0f, snap.PerceivedAmbientAmount);
    }

    [Fact]
    public void Cycling_YieldsMoreMadraInHigherDensityAura_RelativeToStageAndCoreDensity()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Two separate fields: thin (0.6x) vs rich (2.4x), ample amount so neither depletes in 1s.
        engine.SpawnAdminAuraField("StartingValley_Center", 82f, 82f, AuraAspects.Pure, radius: 3f, amountPerCell: 300f, density: 0.6f);
        engine.SpawnAdminAuraField("StartingValley_Center", 122f, 122f, AuraAspects.Pure, radius: 3f, amountPerCell: 300f, density: 2.4f);

        var lowFieldFound = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundLowField",
            Stage = "Foundation",
            CoreDensity = 0f,
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 10f,
            MadraMax = 100f,
            MadraRegenRate = 0.01f,
            ZoneId = "StartingValley_Center",
            X = 82f,
            Y = 82f
        };

        var highFieldFound = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundHighField",
            Stage = "Foundation",
            CoreDensity = 0f,
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 10f,
            MadraMax = 100f,
            MadraRegenRate = 0.01f,
            ZoneId = "StartingValley_Center",
            X = 122f,
            Y = 122f
        };

        var lowFieldCopper = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperLowField",
            Stage = "Copper",
            CoreDensity = 180f,
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 10f,
            MadraMax = 100f,
            MadraRegenRate = 0.01f,
            ZoneId = "StartingValley_Center",
            X = 82f,
            Y = 82f
        };

        engine.EnterWorld("conn-lf", lowFieldFound);
        engine.EnterWorld("conn-hf", highFieldFound);
        engine.EnterWorld("conn-lc", lowFieldCopper);

        engine.SetCoreAction("conn-lf", CoreAction.Cycle);
        engine.SetCoreAction("conn-hf", CoreAction.Cycle);
        engine.SetCoreAction("conn-lc", CoreAction.Cycle);

        for (var i = 0; i < 30; i++) engine.StepOnce(); // 1 second

        engine.TryGetCharacterState("conn-lf", out var lf);
        engine.TryGetCharacterState("conn-hf", out var hf);
        engine.TryGetCharacterState("conn-lc", out var lc);

        var lfGain = lf!.MadraCurrent - 10f;
        var hfGain = hf!.MadraCurrent - 10f;
        var lcGain = lc!.MadraCurrent - 10f;

        Assert.True(hfGain > lfGain * 2.5f,
            $"Expected denser aura (2.4x) to yield much more Madra than thin aura (0.6x): high={hfGain}, low={lfGain}.");
        Assert.True(lfGain > lcGain * 1.8f,
            $"Expected Foundation (0% density) to get more Madra per unit from 0.6x aura than dense Copper: found={lfGain}, copper={lcGain}.");
    }

    [Fact]
    public void CastStriker_ReleasesLessAuraThanMadraSpent_IntoArea()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Stand on empty ground inside chunk (0, 0) outside all landmark radii.
        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "AuraReleaser",
            Stage = "Copper",
            CoreDensity = 150f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 60f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = -2f,
            Y = 2f
        };

        engine.EnterWorld("conn-rel", caster);

        var beforeOrigin = engine.SampleAuraAt("StartingValley_Center", -2f, 2f);
        var beforeAhead = engine.SampleAuraAt("StartingValley_Center", -2f, 5.5f);
        Assert.Equal(0f, beforeOrigin.Amount);
        Assert.Equal(0f, beforeAhead.Amount);

        Assert.True(engine.TryCastStriker("conn-rel", out _, out _));

        var afterOrigin = engine.SampleAuraAt("StartingValley_Center", -2f, 2f);
        var afterAhead = engine.SampleAuraAt("StartingValley_Center", -2f, 5.5f);
        var totalReleased = afterOrigin.Amount + afterAhead.Amount;

        Assert.Equal(AuraAspects.Fire, afterOrigin.Aspect);
        Assert.Equal(AuraAspects.Fire, afterAhead.Aspect);
        Assert.True(totalReleased > 0f, "Expected Striker cast to release Fire Vital Aura into the area.");
        Assert.True(
            totalReleased < TickEngine.StrikerMadraCost,
            $"Released aura ({totalReleased}) must be strictly less than Madra spent ({TickEngine.StrikerMadraCost}).");

        // Released density reflects caster's single continuous CoreDensity rating (no stage lookup needed).
        var expectedDensity = CoreDensityScale.ToDensityRating(150f);
        Assert.InRange(afterOrigin.Density, expectedDensity - 0.05f, expectedDensity + 0.05f);
    }

    [Fact]
    public void AdminSpawnAuraField_VisibleToCopperSight_AndHiddenFromFoundation()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var spawned = engine.SpawnAdminAuraField(
            "StartingValley_Center",
            x: 202f,
            y: 202f,
            aspect: AuraAspects.Sword,
            radius: 6f,
            amountPerCell: 250f,
            density: 2.2f);

        Assert.Equal(AuraAspects.Sword, spawned.Aspect);
        Assert.True(spawned.CellsInfused > 1);

        var foundation = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundObserver",
            Stage = "Foundation",
            ZoneId = "StartingValley_Center",
            X = 202f,
            Y = 202f
        };
        var copper = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperObserver",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 202f,
            Y = 202f
        };

        engine.EnterWorld("conn-fo", foundation);
        engine.EnterWorld("conn-co", copper);
        engine.StepOnce();

        var foundSnap = engine.BuildWorldSnapshotForConnection("conn-fo")!;
        Assert.Null(foundSnap.AuraCells);
        Assert.Null(foundSnap.SelfCore!.PerceivedAmbientAmount);

        var copperSnap = engine.BuildWorldSnapshotForConnection("conn-co")!;
        Assert.NotNull(copperSnap.AuraCells);
        Assert.Contains(copperSnap.AuraCells!, c => c.Aspect == AuraAspects.Sword && c.Amount >= 200f && c.Density >= 2.0f);
        Assert.Equal(AuraAspects.Sword, copperSnap.SelfCore!.PerceivedAmbientAspect);
        Assert.True(copperSnap.SelfCore.PerceivedAmbientAmount >= 200f);
    }
}
