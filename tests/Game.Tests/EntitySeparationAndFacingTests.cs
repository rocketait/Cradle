using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class EntitySeparationAndFacingTests
{
    [Fact]
    public void EntitySeparationRules_SoftPush_SeparatesOverlappingBodiesByMass()
    {
        float ax = 0f, ay = 0f;
        float bx = 0.2f, by = 0f;
        var moved = EntitySeparationRules.TrySeparate(
            ref ax,
            ref ay,
            EntitySeparationRules.PlayerRadius,
            EntitySeparationRules.PlayerMass,
            ref bx,
            ref by,
            EntitySeparationRules.NpcRadius,
            EntitySeparationRules.NpcMass);

        Assert.True(moved);
        var dist = MathF.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        Assert.True(dist > 0.2f, $"Expected bodies to separate, dist={dist}");
        Assert.True(dist < EntitySeparationRules.PlayerRadius + EntitySeparationRules.NpcRadius + 0.05f);
        // Equal-ish masses → both should have moved away from the midpoint.
        Assert.True(ax < 0.05f);
        Assert.True(bx > 0.15f);
    }

    [Fact]
    public void EntitySeparationRules_NoOverlap_DoesNothing()
    {
        float ax = 0f, ay = 0f;
        float bx = 3f, by = 0f;
        var moved = EntitySeparationRules.TrySeparate(
            ref ax, ref ay, 0.4f, 1f,
            ref bx, ref by, 0.4f, 1f);
        Assert.False(moved);
        Assert.Equal(0f, ax);
        Assert.Equal(3f, bx);
    }

    [Fact]
    public void MovementInput_Sanitize_PreservesFacingWhenStationary()
    {
        var input = new MovementInput(0f, 0f, FacingX: 0f, FacingY: -1f, HasFacing: true).Sanitize();
        Assert.True(input.IsZero);
        Assert.True(input.HasFacing);
        Assert.Equal(0f, input.FacingX, 3);
        Assert.Equal(-1f, input.FacingY, 3);
    }

    [Fact]
    public void TickEngine_KeyboardFacing_RotatesWithoutMoving()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Turner",
            ZoneId = "StartingValley_Center",
            X = 10f,
            Y = 10f,
            Z = 0f
        };
        engine.EnterWorld("conn-turn", character);

        Assert.True(engine.SetPlayerInput(
            "conn-turn",
            new MovementInput(0f, 0f, FacingX: 1f, FacingY: 0f, HasFacing: true)));

        for (var i = 0; i < 5; i++)
        {
            engine.StepOnce();
        }

        engine.TryGetCharacterState("conn-turn", out var after);
        Assert.NotNull(after);
        Assert.Equal(10f, after!.X, 2);
        Assert.Equal(10f, after.Y, 2);

        var snap = engine.BuildWorldSnapshotForConnection("conn-turn");
        var self = Assert.Single(snap!.Entities, e => e.CharacterId == character.Id);
        Assert.True(self.FacingX > 0.9f, $"Expected facing +X after rotate-in-place, got ({self.FacingX},{self.FacingY})");
        Assert.True(MathF.Abs(self.FacingY) < 0.2f);
    }

    [Fact]
    public void TickEngine_BumperCars_PushStackedPlayersApart()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var a = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BumpA",
            ZoneId = "StartingValley_Center",
            X = 12f,
            Y = 12f,
            Z = 0f
        };
        var b = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BumpB",
            ZoneId = "StartingValley_Center",
            X = 12.15f,
            Y = 12f,
            Z = 0f
        };
        engine.EnterWorld("conn-a", a);
        engine.EnterWorld("conn-b", b);

        for (var i = 0; i < 8; i++)
        {
            engine.StepOnce();
        }

        engine.TryGetCharacterState("conn-a", out var afterA);
        engine.TryGetCharacterState("conn-b", out var afterB);
        Assert.NotNull(afterA);
        Assert.NotNull(afterB);
        var dist = MathF.Sqrt(
            (afterB!.X - afterA!.X) * (afterB.X - afterA.X) +
            (afterB.Y - afterA.Y) * (afterB.Y - afterA.Y));
        Assert.True(
            dist >= EntitySeparationRules.PlayerRadius * 1.6f,
            $"Expected bumper-car separation, dist={dist}");
    }
}
