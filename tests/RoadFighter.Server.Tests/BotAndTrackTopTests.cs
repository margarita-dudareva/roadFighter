using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Games;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>Бот-соперник на сервере и топ-10 по времени на каждой трассе.</summary>
public class BotAndTrackTopTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RaceResult_AwardsNoCoinsForScoreOrWin(bool botWon)
    {
        // монет на трассе не подобрано — значит, и на счёт ничего: ни за очки, ни за победу
        const int expectedCoins = 0;
        await using var server = await TestServer.StartAsync();
        using var player = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var human = new RaceStanding(player.UserId, "Alice", botWon ? 2 : 1, 2500, Finished: true, RaceTimeMs: 50_000, default);
        var bot = new RaceStanding(GameSession.BotUserId, GameSession.BotLogin, botWon ? 1 : 2,
            botWon ? 2600 : 2400, Finished: true, RaceTimeMs: botWon ? 40_000 : 60_000, default);
        var recorder = server.Services.GetRequiredService<IRaceResultsRecorder>();

        var results = await recorder.RecordAsync(1, Track.Bridge,
            botWon ? [bot, human] : [human, bot], CancellationToken.None);

        var playerResult = Assert.Single(results, result => result.UserId == player.UserId);
        Assert.Equal(expectedCoins, playerResult.CoinsEarned);
        Assert.Equal(2500, playerResult.Score);
        Assert.Equal(0, Assert.Single(results, result => result.UserId == GameSession.BotUserId).CoinsEarned);

        await player.SendAsync(new GetProfileMessage(player.Token));
        var profile = await player.WaitForAsync<ProfileMessage>();
        Assert.Equal(500 + expectedCoins, profile.Coins);
        Assert.Equal(2500, profile.BestScore);
    }

    [Fact]
    public async Task StartGame_Alone_RacesAgainstServerBot()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        await alice.SendAsync(new CreateRoomMessage(alice.Token, "solo", 2, IsPrivate: true));
        await alice.WaitForAsync<RoomStateMessage>();

        await alice.SendAsync(new StartGameMessage(alice.Token));
        var started = await alice.WaitForAsync<RaceStartedMessage>();
        var bot = Assert.Single(started.Participants, p => p.IsBot);
        Assert.Equal((GameSession.BotUserId, GameSession.BotLogin), (bot.UserId, bot.Login));

        // Бот едет сам, без ввода от клиентов.
        await alice.WaitForAsync<RaceSnapshotMessage>(s => s.Racers.Single(r => r.UserId == bot.UserId).State.Distance > 50);

        await using (alice.StartDriving())
        {
            var results = (await RaceHelpers.WaitForResultsAsync(alice)).Results;
            Assert.Equal(["Alice", GameSession.BotLogin], results.Select(r => r.Login).Order(StringComparer.Ordinal));
            Assert.Equal(0, results.Single(r => r.UserId == bot.UserId).CoinsEarned);
        }

        // В БД бота нет: в рекордах только Alice.
        await alice.SendAsync(new GetTopScoresMessage(alice.Token, 10));
        Assert.Equal(["Alice"], (await alice.WaitForAsync<TopScoresMessage>()).Entries.Select(e => e.Login));
    }

    [Fact]
    public async Task BotFinishedFirst_TakesFirstPlace_AndRaceWaitsForPlayer()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        await alice.SendAsync(new CreateRoomMessage(alice.Token, "solo", 2, IsPrivate: true));
        await alice.WaitForAsync<RoomStateMessage>();
        await alice.SendAsync(new StartGameMessage(alice.Token));
        await alice.WaitForAsync<RaceStartedMessage>();

        // Alice стоит на старте, пока бот не доедет: заезд не кончается — он ждёт игрока
        await alice.WaitForAsync<RaceSnapshotMessage>(
            s => s.Racers.Single(r => r.UserId == GameSession.BotUserId).State.Finished, timeout: TimeSpan.FromSeconds(60));

        await using (alice.StartDriving())
        {
            var results = (await RaceHelpers.WaitForResultsAsync(alice)).Results;
            Assert.Equal([(GameSession.BotLogin, 1, true), ("Alice", 2, true)], results.Select(r => (r.Login, r.Place, r.Finished)));
            Assert.True(results[0].RaceTimeMs < results[1].RaceTimeMs);
        }
    }

    [Fact]
    public async Task QuickMatch_WithoutOpponent_GivesBotAfterDelay()
    {
        await using var server = await TestServer.StartAsync(configureGame: o => o.QuickMatchBotDelay = TimeSpan.FromMilliseconds(200));
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        await alice.SendAsync(new QuickMatchMessage(alice.Token, Track.Forest));
        Assert.Equal(PacketType.QuickMatch, (await alice.ExpectAsync<AckMessage>()).RequestType);

        var room = await alice.WaitForAsync<RoomStateMessage>();
        Assert.Equal(Track.Forest, room.Room.Track);
        var started = await alice.WaitForAsync<RaceStartedMessage>();
        Assert.Contains(started.Participants, p => p.IsBot);
        Assert.Contains(started.Participants, p => p.UserId == alice.UserId);
    }

    [Fact]
    public async Task QuickMatch_CancelledBeforeDelay_GivesNoBot()
    {
        await using var server = await TestServer.StartAsync(configureGame: o => o.QuickMatchBotDelay = TimeSpan.FromMilliseconds(300));
        var games = server.Services.GetService(typeof(GameManager)) as GameManager;
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        await alice.SendAsync(new QuickMatchMessage(alice.Token));
        await alice.ExpectAsync<AckMessage>();
        await alice.SendAsync(new CancelQuickMatchMessage(alice.Token));
        await alice.ExpectAsync<AckMessage>();

        await Task.Delay(600);
        Assert.Equal(0, games!.RoomCount);
    }

    [Fact]
    public async Task TrackTop_ListsBestTimePerPlayer_FastestFirst()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        await alice.SendAsync(new GetTrackTopMessage(alice.Token, Track.Suburbs, 10));
        Assert.Empty((await alice.WaitForAsync<TrackTopMessage>()).Entries);

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "top", 2, false));
        var room = (await alice.WaitForAsync<RoomStateMessage>()).Room;
        await bob.SendAsync(new JoinRoomMessage(bob.Token, room.RoomId));
        await alice.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);

        // Два заезда: в первом Bob приезжает вторым, во втором — тоже, но топ берёт лучшее время каждого.
        for (var race = 0; race < 2; race++)
        {
            await alice.SendAsync(new StartGameMessage(alice.Token));
            await alice.WaitForAsync<RaceStartedMessage>();
            await using (alice.StartDriving())
            await using (bob.StartDriving(RaceInput.None)) // стоит на старте, но шлёт ввод, как настоящий клиент
            {
                await RaceHelpers.WaitUntilFinishedAsync(alice);
            }

            await using (bob.StartDriving())
            {
                await RaceHelpers.WaitForResultsAsync(alice);
            }

            await alice.WaitForAsync<RoomStateMessage>(s => s.Room.Status == RoomStatus.Waiting);
        }

        await bob.SendAsync(new GetTrackTopMessage(bob.Token, Track.Suburbs, 10));
        var top = await bob.WaitForAsync<TrackTopMessage>();
        Assert.Equal(Track.Suburbs, top.Track);
        Assert.Equal([(1, "Alice"), (2, "Bob")], top.Entries.Select(e => (e.Rank, e.Login)));
        Assert.True(top.Entries[0].RaceTimeMs < top.Entries[1].RaceTimeMs);

        await bob.SendAsync(new GetTrackTopMessage(bob.Token, Track.Suburbs, 1));
        Assert.Single((await bob.WaitForAsync<TrackTopMessage>()).Entries);

        await bob.SendAsync(new GetTrackTopMessage(bob.Token, Track.Forest, 10));
        Assert.Empty((await bob.WaitForAsync<TrackTopMessage>()).Entries);

        await bob.SendAsync(new GetTrackTopMessage(bob.Token, (Track)42, 10));
        Assert.Equal(ErrorCode.InvalidRoomSettings, (await bob.WaitForAsync<ErrorMessage>()).Code);
    }
}
