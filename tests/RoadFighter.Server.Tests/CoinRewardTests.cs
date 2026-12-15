using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Games;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

/// <summary>Монеты на трассе: сервер считает подобранные, начисляет их на счёт и выдаёт «Скупого рыцаря».</summary>
public class CoinRewardTests
{
    [Fact]
    public async Task PickedCoins_AreCredited_EvenWithoutFinish_AndAllCoinsGiveAchievement()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var recorder = server.Services.GetRequiredService<IRaceResultsRecorder>();

        // не доехала, но подобрала 3 монеты из 10: награда только за монеты, ачивки нет
        RaceStanding[] unfinished =
            [new(alice.UserId, "Alice", 1, 0, Finished: false, RaceTimeMs: 0, new RaceDrivingStats(1, 1, 0, CoinsCollected: 3, CoinsTotal: 10))];
        var first = Assert.Single(await recorder.RecordAsync(1, Track.Suburbs, unfinished, CancellationToken.None));
        Assert.Equal((3 * RaceRules.CoinValue, 3, 10), (first.CoinsEarned, first.CoinsCollected, first.CoinsTotal));
        await recorder.GrantAchievementsAsync(unfinished, CancellationToken.None);

        // доехала и собрала все: монеты + очки, и ачивка
        RaceStanding[] allCoins =
            [new(alice.UserId, "Alice", 1, 2000, Finished: true, RaceTimeMs: 40_000, new RaceDrivingStats(1, 1, 0, CoinsCollected: 10, CoinsTotal: 10))];
        var second = Assert.Single(await recorder.RecordAsync(1, Track.Suburbs, allCoins, CancellationToken.None));
        Assert.Equal(10 * RaceRules.CoinValue + 2000 / 10, second.CoinsEarned);
        await recorder.GrantAchievementsAsync(allCoins, CancellationToken.None);

        await alice.SendAsync(new GetProfileMessage(alice.Token));
        var profile = await alice.WaitForAsync<ProfileMessage>();
        Assert.Contains(profile.Achievements, a => a.Code == AchievementCodes.AllRaceCoins);
        // каждое полученное достижение (первый заезд, 1000 очков, все монеты) добавляет свою награду
        Assert.Equal(500 + first.CoinsEarned + second.CoinsEarned + profile.Achievements.Count * AchievementCodes.RewardCoins, profile.Coins);
    }

    [Fact]
    public async Task FullRace_ServerCountsCoins_AndCreditsThemToProfile()
    {
        // трасса подлиннее тестовой по умолчанию, чтобы на ней были монеты
        await using var server = await TestServer.StartAsync(configureGame: o =>
        {
            o.TrackPieces = 8;
            o.RaceTimeLimit = TimeSpan.FromSeconds(60);
        });
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await alice.SendAsync(new CreateRoomMessage(alice.Token, "coins", 2, false));
        var room = (await alice.WaitForAsync<RoomStateMessage>()).Room;
        await bob.SendAsync(new JoinRoomMessage(bob.Token, room.RoomId));
        await alice.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        var started = await alice.WaitForAsync<RaceStartedMessage>();
        var coinsOnTrack = new RaceWorld(TrackLayout.For(started.Track, started.TrackPieces), started.Seed).Coins.Count;

        await using (alice.StartDriving())
        await using (bob.StartDriving())
        {
            var results = (await RaceHelpers.WaitForResultsAsync(alice)).Results;
            foreach (var entry in results)
            {
                Assert.Equal(coinsOnTrack, entry.CoinsTotal);
                // подобранные монеты — всегда; за очки и победу — только доехавшим
                var forResult = entry.Finished ? entry.Score / 10 + (entry.Place == 1 ? 50 : 0) : 0;
                var bolide = entry.BolideCaught ? RaceRules.BolidePrizeCoins : 0;
                Assert.Equal(entry.CoinsCollected * RaceRules.CoinValue + bolide + forResult, entry.CoinsEarned);
            }

            await RaceHelpers.SettledProfileAsync(alice, 500 + results.Single(r => r.UserId == alice.UserId).CoinsEarned);
        }
    }
}
