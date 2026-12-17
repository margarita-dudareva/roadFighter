using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Tests;

public class WolfChaseTests
{
    [Theory]
    // водители едут с газом по своим полосам и уходят с полосы, когда волк идёт на таран; зерно подобрано так,
    // чтобы на их пути не оказалось препятствий, после которых машину догоняет волк
    [InlineData(false, 6)]
    [InlineData(true, 6)]
    public void Chase_FinishesBothCarsWhenWolfHitsTwentyObstacles(bool withBot, int seed)
    {
        var layout = TrackLayout.For(Track.Countryside, trackPieces: 3);
        var race = new RaceSimulation(layout, seed);
        var first = race.AddPlayer(1, "Alice", CarStats.Base);
        var second = withBot ? race.AddBot(-1, "Бот", CarStats.Base) : race.AddPlayer(2, "Bob", CarStats.Base);
        var drivers = withBot ? new[] { new RamDodger(first, layout, seed) } : [new RamDodger(first, layout, seed), new(second, layout, seed)];
        Assert.NotEqual(first.Racer.CarX, second.Racer.CarX);
        var hits = 0;
        var rams = 0;
        var passedOrdinaryFinish = false;

        while (!race.IsOver && race.Time < 120)
        {
            foreach (var driver in drivers)
                driver.Drive(race);
            if (drivers[0].Phase(race) == WolfRamPhase.Charging)
                rams++;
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
        Assert.True(rams > 0, "за погоню волк хотя бы раз идёт на таран");
        Assert.False(race.Chase!.Value.Caught);
        Assert.Equal(20, hits);
        Assert.True(first.Racer.Finished);
        Assert.True(second.Racer.Finished);
        Assert.Equal(first.Racer.RaceTime, second.Racer.RaceTime);
    }

    [Fact]
    public void Ram_ScheduleIsDeterministic_AndPhasesGoInOrder()
    {
        var layout = TrackLayout.For(Track.Countryside);
        var course = new WolfChaseCourse(layout, seed: 5);
        var copy = new WolfChaseCourse(layout, seed: 5);
        var previous = WolfRamPhase.None;
        var rams = 0;
        for (var tick = 0; tick < 120 * RaceRules.TickRate; tick++)
        {
            var time = tick * RaceRules.TickSeconds;
            var phase = course.RamPhaseAt(time);
            Assert.Equal(phase, copy.RamPhaseAt(time)); // клиент считает то же расписание, что и сервер
            if (time < WolfChaseCourse.FirstRamTime)
                Assert.Equal(WolfRamPhase.None, phase);
            if (phase != previous)
            {
                var expected = previous switch
                {
                    WolfRamPhase.None => WolfRamPhase.Aiming,
                    WolfRamPhase.Aiming => WolfRamPhase.Charging,
                    WolfRamPhase.Charging => WolfRamPhase.Recoil,
                    _ => WolfRamPhase.None,
                };
                Assert.Equal(expected, phase);
                if (phase == WolfRamPhase.Aiming)
                    rams++;
            }
            previous = phase;
        }
        Assert.InRange(rams, 9, 13); // примерно раз в 9–12 секунд
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ram_CatchesCarThatStaysInLane_AndMissesCarThatDodges(bool dodge)
    {
        var layout = ChaseWithoutObstaclesOnRoad();
        var race = new RaceSimulation(layout, seed: 1);
        var player = race.AddPlayer(1, "Alice", CarStats.Base);
        var driver = new RamDodger(player, layout, 1, dodge);
        var course = new WolfChaseCourse(layout, 1);
        var firstRamOver = false;

        while (!race.IsOver && !firstRamOver)
        {
            driver.Drive(race);
            var phase = course.RamPhaseAt(race.Time);
            race.Step();
            firstRamOver = phase == WolfRamPhase.Recoil && course.RamPhaseAt(race.Time) == WolfRamPhase.None;
            if (race.Chase!.Value.Caught)
                Assert.Equal(WolfRamPhase.Charging, phase); // поймал именно рывок, а не обычная погоня
        }

        Assert.Equal(!dodge, race.Chase!.Value.Caught);
    }

    /// <summary>Погоня, где все препятствия стоят за обочиной: волка к машине подводит только таран.</summary>
    private static TrackLayout ChaseWithoutObstaclesOnRoad()
    {
        var countryside = TrackLayout.For(Track.Countryside);
        return new TrackLayout
        {
            Track = Track.Countryside,
            TrackPieces = countryside.TrackPieces,
            RoadLeft = countryside.RoadLeft,
            RoadRight = countryside.RoadRight,
            PlayerStartX = countryside.PlayerStartX,
            FinishStripeY = countryside.FinishStripeY,
            MudSprite = null,
            WolfHitsToFinish = countryside.WolfHitsToFinish,
            Lanes = countryside.Lanes,
            Obstacles = [new(new SpriteSize(10, 10), 1, [new(countryside.RoadLeft - 80)])],
        };
    }

    /// <summary>Водитель для тестов: газ, своя полоса; когда волк целится в его полосу — уходит на соседнюю.</summary>
    private sealed class RamDodger(RaceParticipant participant, TrackLayout layout, int seed, bool dodge = true)
    {
        private readonly WolfChaseCourse _course = new(layout, seed);
        private readonly float _homeX = participant.Racer.CarX;
        private WolfRamPhase _phase;
        private float _targetX;
        private int _seq;

        public WolfRamPhase Phase(RaceSimulation race) => _course.RamPhaseAt(race.Time);

        public void Drive(RaceSimulation race)
        {
            var phase = Phase(race);
            if (phase == WolfRamPhase.Aiming && _phase != WolfRamPhase.Aiming)
                _targetX = race.Participants.Where(p => !p.Left).MinBy(p => p.Racer.Distance)!.Racer.CarX;
            _phase = phase;

            var x = participant.Racer.CarX;
            var goal = _homeX;
            if (dodge && phase is WolfRamPhase.Aiming or WolfRamPhase.Charging or WolfRamPhase.Recoil
                && Math.Abs(_homeX - _targetX) < 30)
                goal = layout.Lanes.Select(lane => (float)lane.X).First(laneX => Math.Abs(laneX - _targetX) > 30);
            var steer = Math.Abs(goal - x) <= 3 ? 0 : Math.Sign(goal - x);
            participant.AddInputs(++_seq, [new RaceInput(Throttle: true, Brake: false, Steer: steer).Pack()]);
        }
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
