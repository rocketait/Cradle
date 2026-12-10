using Game.Core.Models;
using Game.Core.Simulation;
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
        var engine = new TickEngine(tickRatePerSecond: 100);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(120));

        await engine.RunAsync(cts.Token);

        Assert.True(engine.CurrentTick > 0, "Expected TickEngine to advance at least one tick.");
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
}
