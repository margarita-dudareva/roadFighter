using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Tests;

/// <summary>Болид: один раз за заезд выезжает сзади и обгоняет; касание — приз.</summary>
public class BolideTests
{
    /// <summary>Пригород без потока, препятствий и грязи — проверяем только болид.</summary>
    private static TrackLayout EmptyRoad()
    {
        var suburbs = TrackLayout.For(Track.Suburbs);
        return new TrackLayout
        {
            Track = Track.Suburbs, RoadLeft = suburbs.RoadLeft, RoadRight = suburbs.RoadRight,
            PlayerStartX = suburbs.PlayerStartX, FinishStripeY = suburbs.FinishStripeY,
            Lanes = suburbs.Lanes, TrafficSprites = [], Obstacles = [], MudSprite = null,
        };
    }

    [Fact]
    public void BolideSpawnTimeAndLane_DependOnlyOnSeed()
    {
        var a = new RaceWorld(TrackLayout.For(Track.Bridge), 9);
        var b = new RaceWorld(TrackLayout.For(Track.Bridge), 9);
        Assert.Equal((a.BolideSpawnTime, a.BolideX), (b.BolideSpawnTime, b.BolideX));
        Assert.InRange(a.BolideSpawnTime, RaceRules.BolideSpawnMinSeconds, RaceRules.BolideSpawnMaxSeconds);
        Assert.Contains(a.Layout.Lanes, lane => lane.X == a.BolideX && lane.Speed > 0);
    }

    [Fact]
    public void CarInBolideLane_CatchesIt_OtherwiseBolidePassesOnce()
    {
        var world = new RaceWorld(EmptyRoad(), 5);
        var otherLane = world.Layout.Lanes.First(l => l.Speed > 0 && l.X != world.BolideX).X;
        var catcher = new Racer(world, CarStats.Base);
        var dodger = new Racer(world, CarStats.Base);

        for (var tick = 0; tick < (world.BolideSpawnTime + 5) * RaceRules.TickRate; tick++)
        {
            var time = tick * RaceRules.TickSeconds;
            // обе машины едут не спеша: одна — в полосе болида, другая — в соседней
            catcher.Step(new RaceInput(catcher.Speed < 150, false, SteerTo(catcher, world.BolideX)), time);
            dodger.Step(new RaceInput(dodger.Speed < 150, false, SteerTo(dodger, otherLane)), time);
            if (catcher.RaceTime < world.BolideSpawnTime)
                Assert.Equal(BolidePhase.Waiting, catcher.Bolide);
        }

        Assert.True(catcher.BolideCaught);
        Assert.Equal(BolidePhase.Gone, dodger.Bolide);
    }

    [Fact]
    public void BolideState_SurvivesSnapshotBytes()
    {
        var world = new RaceWorld(EmptyRoad(), 5);
        var racer = new Racer(world, CarStats.Base);
        for (var tick = 0; racer.Bolide != BolidePhase.Racing; tick++)
            racer.Step(new RaceInput(racer.Speed < 100, false, 0), tick * RaceRules.TickSeconds);

        var writer = new PayloadWriter();
        racer.Capture().Write(writer);
        var reader = new PayloadReader(writer.ToArray());
        var state = RacerState.Read(ref reader);

        var restored = new Racer(world, CarStats.Base);
        restored.Restore(state);
        Assert.Equal((racer.Bolide, racer.BolideY), (restored.Bolide, restored.BolideY));
    }

    [Fact]
    public void WolfChase_HasNoBolide() =>
        Assert.Equal(float.PositiveInfinity, new RaceWorld(TrackLayout.For(Track.Countryside), 3).BolideSpawnTime);

    private static int SteerTo(Racer racer, float x) => Math.Abs(racer.CarX - x) > 1 ? Math.Sign(x - racer.CarX) : 0;
}
