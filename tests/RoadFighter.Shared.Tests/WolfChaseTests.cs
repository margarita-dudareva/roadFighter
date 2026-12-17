using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Tests;

public class WolfChaseTests
{
    [Theory]
    // обе машины едут прямо с газом: зерно подобрано так, чтобы на их полосах не оказалось препятствий,
    // от которых машину догоняет волк
    [InlineData(false, 6)]
    [InlineData(true, 1)]
    public void Chase_FinishesBothCarsWhenWolfHitsTwentyObstacles(bool withBot, int seed)
    {
        var layout = TrackLayout.For(Track.Countryside, trackPieces: 3);
        var race = new RaceSimulation(layout, seed);
        var first = race.AddPlayer(1, "Alice", CarStats.Base);
        var second = withBot ? race.AddBot(-1, "Бот", CarStats.Base) : race.AddPlayer(2, "Bob", CarStats.Base);
        var gas = new RaceInput(Throttle: true, Brake: false, Steer: 0).Pack();
        first.AddInputs(1, [gas]);
        second.AddInputs(1, [gas]);
        Assert.NotEqual(first.Racer.CarX, second.Racer.CarX);
        var hits = 0;
        var passedOrdinaryFinish = false;

        while (!race.IsOver && race.Time < 120)
        {
            race.Step();
            var count = race.Chase!.Value.Hits;
            Assert.InRange(count, hits, hits + 1);
            hits = count;
            if (first.Racer.Distance > layout.FinishDistance && hits < layout.WolfHitsToFinish)
            {
                passedOrdinaryFinish = true;
                Assert.False(first.Racer.Finished);
            }
        }

        Assert.True(passedOrdinaryFinish);
        Assert.False(race.Chase!.Value.Caught);
        Assert.Equal(20, hits);
        Assert.True(first.Racer.Finished);
        Assert.True(second.Racer.Finished);
        Assert.Equal(first.Racer.RaceTime, second.Racer.RaceTime);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Chase_WolfContactEndsTheRaceForBothCars(bool caughtBot)
    {
        var race = new RaceSimulation(TrackLayout.For(Track.Countryside), seed: 1);
        var partner = race.AddPlayer(1, "Alice", CarStats.Base);
        var victim = caughtBot ? race.AddBot(-1, "Бот", CarStats.Base) : race.AddPlayer(2, "Bob", CarStats.Base);
        var gas = new RaceInput(Throttle: true, Brake: false, Steer: 0).Pack();
        partner.AddInputs(1, [gas]);
        victim.AddInputs(1, [gas]);
        for (var tick = 0; tick < 45; tick++)
            race.Step();

        Assert.False(race.IsOver);
        var wolf = race.Chase!.Value;
        var contactDistance = wolf.Distance + RaceRules.CarHeight - 8;
        partner.Racer.Restore(partner.Racer.Capture() with { Distance = contactDistance + 80 });
        victim.Racer.Restore(victim.Racer.Capture() with { Distance = contactDistance, CarX = wolf.X, Speed = 0, BlinkTime = 1 });
        victim.AddInputs(2, [RaceInput.None.Pack()]);

        race.Step();

        Assert.True(race.Chase!.Value.Caught);
        Assert.Equal(wolf.Hits, race.Chase.Value.Hits);
        Assert.True(race.IsOver);
        Assert.All(race.Participants, participant => Assert.False(participant.Racer.Finished));
        var finalTick = race.Tick;
        race.Step();
        Assert.Equal(finalTick, race.Tick);
    }

    [Fact]
    public void ChickenCrossesInTheSharedWorldWhenCarsApproach()
    {
        var layout = TrackLayout.For(Track.Countryside);
        var course = new WolfChaseCourse(layout, seed: 1);
        var chicken = Enumerable.Range(0, 40).Select(course.GetObstacle)
            .First(obstacle => obstacle.Placement.EndX.HasValue);

        Assert.Equal(chicken.Placement.StartX, WolfChaseCourse.ObstacleX(chicken, 0));
        var onRoad = WolfChaseCourse.ObstacleX(chicken, chicken.WorldY - 100);
        Assert.InRange(onRoad, layout.RoadLeft, layout.RoadRight);
        Assert.True(chicken.IsGone(WolfChaseCourse.ObstacleX(chicken, chicken.WorldY + 120)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Chase_CarContactSpinsAndSlowsBothCars(bool sideContact)
    {
        var race = new RaceSimulation(TrackLayout.For(Track.Countryside), seed: 1);
        var first = race.AddPlayer(1, "Alice", CarStats.Base).Racer;
        var second = race.AddPlayer(2, "Bob", CarStats.Base).Racer;
        first.Restore(first.Capture() with { CarX = sideContact ? 154 : 160, Distance = 120, Speed = 130 });
        second.Restore(second.Capture() with { CarX = 160, Distance = sideContact ? 120 : 150, Speed = 75 });
        var contacts = new List<RaceCollisionKind>();
        first.Collision += contacts.Add;
        second.Collision += contacts.Add;

        race.Step();

        Assert.All([first, second], racer => Assert.True(racer.Flags.HasFlag(RacerFlags.Spinning)));
        Assert.InRange(first.Speed, 0, 115);
        Assert.InRange(second.Speed, 0, 65);
        Assert.Equal([RaceCollisionKind.Racer, RaceCollisionKind.Racer], contacts);
        race.Step();
        Assert.Equal(2, contacts.Count);
    }

    [Fact]
    public void Chase_TeamPacingBrakesGradually()
    {
        var race = new RaceSimulation(TrackLayout.For(Track.Countryside), seed: 1);
        var leader = race.AddPlayer(1, "Alice", CarStats.Base);
        race.AddPlayer(2, "Bob", CarStats.Base);
        leader.Racer.Restore(leader.Racer.Capture() with { Distance = WolfChaseCourse.MaxTeamGap - 1, Speed = 300 });
        leader.AddInputs(1, [new RaceInput(Throttle: true, Brake: false, Steer: 0).Pack()]);

        for (var tick = 0; tick < 12; tick++)
        {
            var before = leader.Racer.Speed;
            race.Step();
            Assert.InRange(before - leader.Racer.Speed, 0, Racer.BrakeDeceleration * RaceRules.TickSeconds + 0.01f);
        }
    }

    [Fact]
    public void Chase_WolfDoesNotJumpToCatchupSpeed()
    {
        var race = new RaceSimulation(TrackLayout.For(Track.Countryside), seed: 1);
        var player = race.AddPlayer(1, "Alice", CarStats.Base);
        player.Racer.Restore(player.Racer.Capture() with { Distance = 200, Speed = 300 });
        player.AddInputs(1, [new RaceInput(Throttle: true, Brake: false, Steer: 0).Pack()]);
        var speed = 0f;
        for (var tick = 0; tick < 30; tick++)
        {
            var before = race.Chase!.Value.Distance;
            race.Step();
            var nextSpeed = (race.Chase.Value.Distance - before) / RaceRules.TickSeconds;
            Assert.InRange(nextSpeed - speed, -float.MaxValue, 200 * RaceRules.TickSeconds);
            speed = nextSpeed;
        }
        Assert.True(speed > 0);
    }
}
