using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Tests;

/// <summary>Монеты на трассе: расстановка по seed и подбор машиной.</summary>
public class CoinTests
{
    [Theory]
    [InlineData(Track.Suburbs)]
    [InlineData(Track.Forest)]
    [InlineData(Track.Bridge)]
    [InlineData(Track.Beach)]
    [InlineData(Track.Mountain)]
    public void Coins_AreDeterministicSortedAndOnTheRoad(Track track)
    {
        var layout = TrackLayout.For(track);
        var a = new RaceWorld(layout, 2026).Coins;
        var b = new RaceWorld(layout, 2026).Coins;

        Assert.Equal(a, b);
        Assert.NotEmpty(a);
        Assert.Equal(a.OrderBy(c => c.WorldY), a);
        Assert.All(a, coin => Assert.InRange(coin.X, layout.RoadLeft, layout.RoadRight));
        Assert.All(a, coin => Assert.InRange(coin.WorldY, RaceRules.PieceHeight, layout.FinishDistance));
        Assert.Equal(Enumerable.Range(0, a.Count), a.Select(c => c.Id));
    }

    [Fact]
    public void Coins_AvoidStaticObstacles()
    {
        foreach (var track in new[] { Track.Suburbs, Track.Forest, Track.Bridge })
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var world = new RaceWorld(TrackLayout.For(track), seed);
                foreach (var coin in world.Coins)
                {
                    Assert.DoesNotContain(world.Obstacles, o => !o.Placement.EndX.HasValue
                        && Math.Abs(o.Placement.StartX - coin.X) < (o.Size.Width + RaceRules.CoinSize) / 2f
                        && coin.WorldY < o.WorldY + o.Size.Height && o.WorldY < coin.WorldY + RaceRules.CoinSize);
                }
            }
        }
    }

    [Fact]
    public void WolfChase_HasNoCoins() =>
        Assert.Empty(new RaceWorld(TrackLayout.For(Track.Countryside), 1).Coins);

    [Fact]
    public void Car_PicksCoinsInItsLane_AndStateSurvivesSnapshot()
    {
        // ищем seed, в котором на трассе есть монеты в полосе старта, и едем прямо по ней
        var layout = TrackLayout.For(Track.Suburbs);
        var (world, inLane) = Enumerable.Range(1, 200)
            .Select(seed => new RaceWorld(layout, seed))
            .Select(w => (World: w, InLane: w.Coins.Count(c => c.X == layout.PlayerStartX && c.WorldY < 3 * RaceRules.PieceHeight)))
            .First(x => x.InLane > 0);

        var racer = new Racer(world, CarStats.Base);
        var gas = new RaceInput(Throttle: true, Brake: false, Steer: 0);
        for (var tick = 0; tick < 12 * RaceRules.TickRate && racer.CarBottom < 3 * RaceRules.PieceHeight; tick++)
            racer.Step(gas, tick * RaceRules.TickSeconds);

        Assert.True(racer.CoinsCollected > 0);
        var state = racer.Capture();
        Assert.Equal(racer.CoinsCollected, state.CoinsCollected(world));
        for (var i = 0; i < world.Coins.Count; i++)
            Assert.Equal(racer.CoinTaken(i), state.CoinTaken[i]);

        var restored = new Racer(world, CarStats.Base);
        restored.Restore(state);
        Assert.Equal(racer.CoinsCollected, restored.CoinsCollected);
        Assert.Equivalent(state, restored.Capture(), strict: true);
    }

    [Fact]
    public void FastCar_DoesNotSkipCoins()
    {
        // На полной скорости за тик машина проходит больше, чем высота монеты, — подбор учитывает путь за тик.
        // Трасса без потока, препятствий и грязи: машина едет прямо по своей полосе до финиша.
        var suburbs = TrackLayout.For(Track.Suburbs);
        var empty = new TrackLayout
        {
            Track = Track.Suburbs, RoadLeft = suburbs.RoadLeft, RoadRight = suburbs.RoadRight,
            PlayerStartX = suburbs.PlayerStartX, FinishStripeY = suburbs.FinishStripeY,
            Lanes = suburbs.Lanes, TrafficSprites = [], Obstacles = [], MudSprite = null,
        };
        var world = Enumerable.Range(1, 300).Select(seed => new RaceWorld(empty, seed))
            .First(w => w.Coins.Count(c => c.X == empty.PlayerStartX) >= 3);
        var racer = new Racer(world, CarStats.Base with { MaxSpeed = 900, Acceleration = 5000 });

        for (var tick = 0; !racer.Finished && tick < 60 * RaceRules.TickRate; tick++)
            racer.Step(new RaceInput(true, false, 0), tick * RaceRules.TickSeconds);

        Assert.True(racer.Finished);
        var inLane = Enumerable.Range(0, world.Coins.Count).Where(i => world.Coins[i].X == empty.PlayerStartX).ToList();
        Assert.All(inLane, i => Assert.True(racer.CoinTaken(i), $"Монета {i} пропущена."));
        Assert.Equal(inLane.Count, racer.CoinsCollected);
    }
}
