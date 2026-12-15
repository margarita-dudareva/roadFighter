using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Tests;

/// <summary>Логика заезда из Shared: её одинаково запускают сервер (источник истины) и клиент (предсказание).</summary>
public class RaceSimulationTests
{
    private static readonly RaceInput Gas = new(Throttle: true, Brake: false, Steer: 0);

    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, -1)]
    [InlineData(true, true, 0)]
    public void RaceInput_PacksIntoOneByte(bool throttle, bool brake, int steer)
    {
        var input = new RaceInput(throttle, brake, steer);
        Assert.Equal(input, RaceInput.Unpack(input.Pack()));
    }

    [Fact]
    public void SameSeedAndInputs_GiveTheSameRace()
    {
        // Так клиентское предсказание совпадает с сервером, пока вводы одинаковые.
        var a = new RaceSimulation(TrackLayout.For(Track.Suburbs), 777);
        var b = new RaceSimulation(TrackLayout.For(Track.Suburbs), 777);
        var pa = a.AddPlayer(1, "a", CarStats.Base);
        var pb = b.AddPlayer(1, "a", CarStats.Base);

        var random = new Random(5);
        for (var tick = 0; tick < 900; tick++)
        {
            var input = new RaceInput(random.Next(10) > 1, random.Next(10) == 0, random.Next(3) - 1).Pack();
            pa.AddInputs(tick + 1, [input]);
            pb.AddInputs(tick + 1, [input]);
            a.Step();
            b.Step();
        }

        Assert.Equivalent(pa.Racer.Capture(), pb.Racer.Capture(), strict: true);
        Assert.True(pa.Racer.Distance > 1000);
    }

    [Fact]
    public void Restore_ThenReplay_EqualsUninterruptedRun()
    {
        // Сверка клиента: состояние сервера + повтор неподтверждённых вводов = то же, что и без перерыва.
        var world = new RaceWorld(TrackLayout.For(Track.Suburbs), 42);
        var continuous = new Racer(world, CarStats.Base);
        var replayed = new Racer(world, CarStats.Base);
        RacerState? checkpoint = null;
        var inputs = new List<(RaceInput Input, float Time)>();

        for (var tick = 0; tick < 600; tick++)
        {
            var time = tick * RaceRules.TickSeconds;
            var input = new RaceInput(true, false, tick / 40 % 3 - 1);
            continuous.Step(input, time);
            if (tick == 300)
                checkpoint = continuous.Capture();
            else if (tick > 300)
                inputs.Add((input, time));
        }

        replayed.Restore(checkpoint!);
        foreach (var (input, time) in inputs)
            replayed.Step(input, time);

        Assert.Equivalent(continuous.Capture(), replayed.Capture(), strict: true);
    }

    [Fact]
    public void Participant_TakesOneNewInputPerTick_IgnoresDuplicates_RepeatsLastWhenLate()
    {
        var race = new RaceSimulation(TrackLayout.For(Track.Suburbs), 1);
        var player = race.AddPlayer(1, "a", CarStats.Base);

        player.AddInputs(1, [Gas.Pack(), Gas.Pack(), Gas.Pack()]);
        player.AddInputs(2, [Gas.Pack(), Gas.Pack()]); // повтор уже полученных — отбрасывается
        race.Step();
        Assert.Equal(1, player.LastProcessedSeq);
        race.Step();
        race.Step();
        Assert.Equal(3, player.LastProcessedSeq);

        // ввод опоздал — машина продолжает с последним (газ), номер подтверждения не растёт
        var speed = player.Racer.Speed;
        race.Step();
        Assert.Equal(3, player.LastProcessedSeq);
        Assert.True(player.Racer.Speed > speed);
    }

    [Fact]
    public void TooManyBufferedInputs_KeepOnlyTheNewest()
    {
        var race = new RaceSimulation(TrackLayout.For(Track.Suburbs), 1);
        var player = race.AddPlayer(1, "a", CarStats.Base);

        player.AddInputs(1, Enumerable.Repeat(Gas.Pack(), 20).ToArray());
        race.Step();
        Assert.Equal(20 - RaceParticipant.MaxBufferedInputs + 1, player.LastProcessedSeq);
    }

    [Fact]
    public void HittingTraffic_SpinsCar()
    {
        // Газ в пол без руля рано или поздно догоняет попутную машину в своей полосе.
        var world = new RaceWorld(TrackLayout.For(Track.Suburbs), 11);
        var racer = new Racer(world, CarStats.Base);
        for (var tick = 0; tick < 30 * RaceRules.TickRate && racer.Hits == 0; tick++)
            racer.Step(Gas, tick * RaceRules.TickSeconds);

        Assert.True(racer.Hits > 0);
        Assert.True(racer.Flags.HasFlag(RacerFlags.Spinning));
        Assert.False(racer.Finished);
    }

    [Theory]
    [InlineData(Track.Suburbs)]
    [InlineData(Track.Forest)]
    [InlineData(Track.Bridge)]
    [InlineData(Track.Beach)]
    [InlineData(Track.Mountain)]
    public void Bot_FinishesFullTrack(Track track)
    {
        // Бот-соперник на сервере должен доезжать: иначе с ним неинтересно.
        var finished = 0;
        for (var seed = 1; seed <= 5; seed++)
        {
            var race = new RaceSimulation(TrackLayout.For(track), seed);
            var bot = race.AddBot(-1, "Бот", CarStats.Base with { MaxSpeed = CarStats.Base.MaxSpeed * 0.92f });
            while (!bot.Racer.Finished && race.Time < 180)
                race.Step();
            if (bot.Racer.Finished)
                finished++;
        }

        Assert.True(finished >= 4, $"Бот доехал в {finished} заездах из 5.");
    }

    [Theory]
    [InlineData(Track.Mountain, 4)]
    [InlineData(Track.Forest, 6)]
    [InlineData(Track.Beach, 5)]
    public void Bot_ContinuesWhenAllLanesAreBlocked(Track track, int seed)
    {
        var race = new RaceSimulation(TrackLayout.For(track), seed);
        var bot = race.AddBot(-1, "Бот", CarStats.Base with { MaxSpeed = CarStats.Base.MaxSpeed * 0.92f });
        var ticksWithoutProgress = 0;
        var previousDistance = bot.Racer.Distance;

        while (!bot.Racer.Finished && race.Time < 180)
        {
            race.Step();
            ticksWithoutProgress = bot.Racer.Distance > previousDistance ? 0 : ticksWithoutProgress + 1;
            previousDistance = bot.Racer.Distance;
            Assert.True(ticksWithoutProgress < 5 * RaceRules.TickRate, $"Бот стоит на месте уже 5 с, время заезда {race.Time:F1} с.");
        }

        Assert.True(bot.Racer.Finished);
    }

    [Theory]
    [InlineData(Track.Beach, 0)] // лужа напитка
    [InlineData(Track.Beach, 1)]
    [InlineData(Track.Bridge, 2)] // ямы
    [InlineData(Track.Bridge, 3)]
    public void SlipperyObstacles_SkidTheCar(Track track, int kind)
    {
        var definition = TrackLayout.For(track).Obstacles[kind];
        Assert.True(definition.IsSlippery);

        // Пустая дорога, на которой есть только это препятствие — прямо на полосе машины.
        var layout = new TrackLayout
        {
            Track = track,
            TrackPieces = 40,
            RoadLeft = 100,
            RoadRight = 220,
            PlayerStartX = 160,
            FinishStripeY = 43,
            MudSprite = null,
            Obstacles = [definition with { Count = 4, Placements = [new(160)] }],
        };
        var racer = new Racer(new RaceWorld(layout, 1), CarStats.Base);
        for (var tick = 0; tick < 60 * RaceRules.TickRate && racer.Skids == 0; tick++)
            racer.Step(Gas, tick * RaceRules.TickSeconds);

        Assert.True(racer.Skids > 0);
        Assert.Equal(0, racer.Hits);
    }

    [Fact]
    public void Forest_HasLogsThatSpinTheCar()
    {
        var layout = TrackLayout.For(Track.Forest);
        Assert.Equal(2, layout.Obstacles.Count(o => o.SpinsCar));
        Assert.Contains(new RaceWorld(layout, 3).Obstacles, o => o.Kind == 1);
    }

    [Fact]
    public void CleanDriving_RequiresMovementAndRestartsAfterAnObstacleHit()
    {
        var layout = new TrackLayout
        {
            Track = Track.Suburbs,
            TrackPieces = 200,
            RoadLeft = 100,
            RoadRight = 220,
            PlayerStartX = 160,
            FinishStripeY = 43,
            MudSprite = null,
            Obstacles = [new(new SpriteSize(30, 20), 1, [new(160)])],
        };
        var race = new RaceSimulation(layout, seed: 1);
        var player = race.AddPlayer(1, "Alice", CarStats.Base);
        var ticks = 10 * RaceRules.TickRate;

        for (var i = 0; i < ticks; i++)
            race.Step();
        Assert.Equal(0, player.LongestCleanDrivingTicks);

        player.AddInputs(1, [Gas.Pack()]);
        for (var i = 0; i < ticks; i++)
            race.Step();
        Assert.Equal(ticks, player.LongestCleanDrivingTicks);

        var obstacle = Assert.Single(race.World.Obstacles);
        player.Racer.Restore(player.Racer.Capture() with { Distance = obstacle.WorldY - 101 });
        race.Step();
        Assert.Equal(ticks, player.LongestCleanDrivingTicks);
        Assert.True(Assert.Single(player.Racer.Capture().ObstacleHit));

        for (var i = 0; i < ticks; i++)
            race.Step();
        Assert.Equal(ticks, player.LongestCleanDrivingTicks);
        race.Step();
        Assert.Equal(ticks + 1, player.LongestCleanDrivingTicks);
    }
}
