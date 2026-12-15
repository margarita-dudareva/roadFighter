using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Tests;

/// <summary>Две передачи, «штраф монет» и перестроение машин потока.</summary>
public class GearsAndTrafficTests
{
    private static readonly RaceInput HighGas = new(Throttle: true, Brake: false, Steer: 0);
    private static readonly RaceInput LowGas = HighGas with { LowGear = true };

    /// <summary>Пустая прямая дорога: только физика машины.</summary>
    private static Racer EmptyRoadRacer() => new(new RaceWorld(new TrackLayout
    {
        Track = Track.Suburbs,
        TrackPieces = 200,
        RoadLeft = 100,
        RoadRight = 220,
        PlayerStartX = 160,
        FinishStripeY = 43,
        MudSprite = null,
    }, seed: 1), CarStats.Base);

    private static void Drive(Racer racer, RaceInput input, float seconds, ref int tick)
    {
        for (var end = tick + (int)(seconds * RaceRules.TickRate); tick < end; tick++)
            racer.Step(input, tick * RaceRules.TickSeconds);
    }

    [Fact]
    public void Input_PacksLowGearBit()
    {
        Assert.Equal(LowGas, RaceInput.Unpack(LowGas.Pack()));
        Assert.False(RaceInput.Unpack(HighGas.Pack()).LowGear);
    }

    [Fact]
    public void LowGear_AcceleratesFaster_ButHasLowerTopSpeed()
    {
        int lowTick = 0, highTick = 0;
        var low = EmptyRoadRacer();
        var high = EmptyRoadRacer();
        Drive(low, LowGas, 0.5f, ref lowTick);
        Drive(high, HighGas, 0.5f, ref highTick);
        Assert.True(low.Speed > high.Speed * 1.5f, $"низкая {low.Speed}, высокая {high.Speed}");

        Drive(low, LowGas, 5f, ref lowTick);
        Drive(high, HighGas, 5f, ref highTick);
        Assert.Equal(CarStats.Base.MaxSpeed * Racer.LowGearMaxSpeedFactor, low.Speed, 0.01f);
        Assert.Equal(CarStats.Base.MaxSpeed, high.Speed, 0.01f);
    }

    [Fact]
    public void ShiftingDown_AtHighSpeed_SlowsGradually()
    {
        var tick = 0;
        var racer = EmptyRoadRacer();
        Drive(racer, HighGas, 5f, ref tick);
        var top = racer.Speed;

        Drive(racer, LowGas, RaceRules.TickSeconds, ref tick);
        Assert.Equal(top - Racer.EngineBrakeDeceleration * RaceRules.TickSeconds, racer.Speed, 0.01f);

        Drive(racer, LowGas, 3f, ref tick);
        Assert.Equal(CarStats.Base.MaxSpeed * Racer.LowGearMaxSpeedFactor, racer.Speed, 0.01f);
    }

    [Fact]
    public void SmartShifting_BeatsHighGearOnlyFromStandstill()
    {
        // разгон на низкой и переключение у её потолка (как у бота) быстрее, чем всё время на высокой
        int smartTick = 0, highTick = 0;
        var smart = EmptyRoadRacer();
        var high = EmptyRoadRacer();
        for (; smartTick < 4 * RaceRules.TickRate; smartTick++)
            smart.Step(HighGas with { LowGear = BotDriver.LowGearFor(smart) }, smartTick * RaceRules.TickSeconds);
        Drive(high, HighGas, 4f, ref highTick);
        Assert.True(smart.Distance > high.Distance, $"{smart.Distance} против {high.Distance}");
    }

    [Fact]
    public void CoinPenalty_TakesCoinsAway_ButNotBelowZero()
    {
        var world = new RaceWorld(TrackLayout.For(Track.Suburbs), 3);
        var pedestrian = Enumerable.Range(0, world.Obstacles.Count)
            .First(i => world.Layout.Obstacles[world.Obstacles[i].Kind].CoinPenalty > 0);
        Assert.True(world.Coins.Count >= 3);

        var state = new Racer(world, CarStats.Base).Capture();
        var hit = (bool[])state.ObstacleHit.Clone();
        hit[pedestrian] = true;
        var coins = new bool[world.Coins.Count];
        coins[0] = coins[1] = coins[2] = true;

        var racer = new Racer(world, CarStats.Base);
        racer.Restore(state with { ObstacleHit = hit, CoinTaken = coins });
        Assert.Equal(3, racer.CoinsPicked);
        Assert.Equal(RaceRules.CoinPenalty, racer.CoinsLost);
        Assert.Equal(3 - RaceRules.CoinPenalty, racer.CoinsCollected);
        Assert.Equal(racer.CoinsCollected, racer.Capture().CoinsCollected(world));

        coins[1] = coins[2] = false;
        racer.Restore(state with { ObstacleHit = hit, CoinTaken = coins });
        Assert.Equal(0, racer.CoinsCollected);
    }

    [Theory]
    [InlineData(Track.Suburbs)]
    [InlineData(Track.Mountain)]
    [InlineData(Track.Bridge)]
    public void LaneChanges_HappenWhereThereAreTwoForwardLanes(Track track)
    {
        var total = Enumerable.Range(1, 5).Sum(seed => new RaceWorld(TrackLayout.For(track), seed).Traffic.LaneChangeCount);
        Assert.True(total >= 10, $"перестроений за 5 заездов: {total}");
    }

    [Theory]
    [InlineData(Track.Forest)]
    [InlineData(Track.Beach)]
    [InlineData(Track.Countryside)]
    public void LaneChanges_DoNotHappenWithOneForwardLane(Track track) =>
        Assert.Equal(0, new RaceWorld(TrackLayout.For(track), 1).Traffic.LaneChangeCount);

    [Theory]
    [InlineData(Track.Suburbs, 1)]
    [InlineData(Track.Suburbs, 2)]
    [InlineData(Track.Mountain, 3)]
    [InlineData(Track.Bridge, 4)]
    public void Traffic_NeverOverlaps_AndLaneChangesAreSmooth(Track track, int seed)
    {
        var layout = TrackLayout.For(track);
        var traffic = new RaceWorld(layout, seed).Traffic;
        var cars = new List<TrafficCar>();
        var previousX = new Dictionary<int, float>();
        var sawLaneChange = false;
        var top = layout.TrackPieces * RaceRules.PieceHeight;

        for (var tick = 0; tick < 70 * RaceRules.TickRate; tick += 2)
        {
            traffic.Collect(cars, 0, top, tick * RaceRules.TickSeconds);
            cars.Sort((a, b) => a.WorldY.CompareTo(b.WorldY));
            for (var i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                sawLaneChange |= car.Turn != 0;
                // плавно: за два тика машина сдвигается вбок не больше чем на пару пикселей
                if (previousX.TryGetValue(car.Id, out var x))
                    Assert.True(Math.Abs(car.X - x) <= 4f, $"машина {car.Id} прыгнула с {x} на {car.X}");
                previousX[car.Id] = car.X;

                for (var j = i + 1; j < cars.Count && cars[j].WorldY < car.WorldY + car.Height; j++)
                {
                    var other = cars[j];
                    var sideBySide = Math.Abs(car.X - other.X) < (car.Width + other.Width) / 2f;
                    Assert.False(sideBySide, $"t={tick * RaceRules.TickSeconds:F2}: машины {car.Id} и {other.Id} наехали друг на друга");
                }
            }
        }

        Assert.True(sawLaneChange);
    }
}
