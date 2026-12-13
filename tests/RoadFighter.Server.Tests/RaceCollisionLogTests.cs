using Microsoft.Extensions.Logging;
using RoadFighter.Server.Games;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

public class RaceCollisionLogTests
{
    [Fact]
    public void LogsOnlySummaryAfterCountingCollisionsForEachParticipant()
    {
        const int seed = 42;
        var source = TrackLayout.For(Track.Suburbs);
        TrackLayout Layout(bool withTraffic) => new()
        {
            Track = source.Track,
            RoadLeft = source.RoadLeft,
            RoadRight = source.RoadRight,
            PlayerStartX = source.PlayerStartX,
            FinishStripeY = source.FinishStripeY,
            Lanes = withTraffic ? source.Lanes : [],
            TrafficSprites = withTraffic ? source.TrafficSprites : [],
            MudSprite = withTraffic ? null : source.MudSprite,
            Obstacles = withTraffic ? [] : source.Obstacles,
        };
        var playerRace = new RaceSimulation(Layout(withTraffic: false), seed);
        var botRace = new RaceSimulation(Layout(withTraffic: true), seed);
        var player = playerRace.AddPlayer(1, "puma", CarStats.Base);
        var bot = botRace.AddBot(-1, "Бот", CarStats.Base);
        var logger = new RecordingLogger();
        var collisionLog = new RaceCollisionLog(logger, [player, bot]);
        var input = new RaceInput(Throttle: true, Brake: false, Steer: 0);

        var obstacles = playerRace.World.Obstacles;
        var stationary = Enumerable.Range(0, obstacles.Count).First(i => obstacles[i].Placement.EndX is null);
        var crossing = Enumerable.Range(0, obstacles.Count).First(i => obstacles[i].Placement.EndX.HasValue);
        var carX = Math.Clamp(obstacles[stationary].Placement.StartX, source.RoadLeft + RaceRules.CarWidth / 2f,
            source.RoadRight - RaceRules.CarWidth / 2f);
        player.Racer.Restore(player.Racer.Capture() with { Distance = obstacles[stationary].WorldY - 101, Speed = 120, CarX = carX });
        player.Racer.Step(input, 0);
        player.Racer.Step(input, RaceRules.TickSeconds); // Продолжающийся контакт не увеличивает счётчик.

        var movingState = player.Racer.Capture();
        movingState.ObstacleX[crossing] = source.PlayerStartX;
        player.Racer.Restore(movingState with { Distance = obstacles[crossing].WorldY - 101, Speed = 120, CarX = source.PlayerStartX });
        player.Racer.Step(input, 0);

        var mud = new List<MudPatch>();
        playerRace.World.Mud.Collect(mud, 0, source.FinishDistance);
        var puddle = mud.First(patch => obstacles.All(obstacle => Math.Abs(obstacle.WorldY - patch.WorldY) > 200));
        player.Racer.Restore(player.Racer.Capture() with { Distance = puddle.WorldY - 90, Speed = 120, CarX = puddle.X + puddle.Width / 2f });
        player.Racer.Step(input, 0);

        var cars = new List<TrafficCar>();
        botRace.World.Traffic.Collect(cars, 0, source.FinishDistance, 0);
        var car = cars.First();
        bot.Racer.Restore(bot.Racer.Capture() with { Distance = car.WorldY - 95, Speed = 120, CarX = car.X });
        bot.Racer.Step(input, 0);

        Assert.Empty(logger.Entries);
        collisionLog.LogSummary();

        Assert.All(logger.Entries, entry => Assert.Equal(RaceCollisionLog.SummaryEvent, entry.Event));
        Assert.Equal(
            [
                "puma: машины потока — 0, препятствия на дороге — 2, движущиеся препятствия — 1.",
                "Бот: машины потока — 1, препятствия на дороге — 0, движущиеся препятствия — 0.",
            ],
            logger.Entries.Select(entry => entry.Message));
    }

    private sealed class RecordingLogger : ILogger
    {
        public List<(EventId Event, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add((eventId, formatter(state, exception)));
    }
}
