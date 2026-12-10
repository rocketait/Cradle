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
}
