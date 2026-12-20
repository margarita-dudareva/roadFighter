using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Games;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>Лобби (список, создание, вход, быстрый поиск) и менеджер игр (несколько комнат параллельно).</summary>
public class LobbyAndGamesTests
{
    [Fact]
    public async Task CreateListJoin_TwoClientsEndUpInSameRoom()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        var room = await CreateRoomAsync(alice, "Трасса 66", maxPlayers: 4);

        await bob.SendAsync(new ListRoomsMessage(bob.Token));
        var listed = Assert.Single((await bob.WaitForAsync<RoomListMessage>()).Rooms);
        Assert.Equal(room.RoomId, listed.RoomId);
        Assert.Equal("Трасса 66", listed.Name);

        await bob.SendAsync(new JoinRoomMessage(bob.Token, listed.RoomId));

        foreach (var client in new[] { alice, bob })
        {
            var state = await client.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
            Assert.Equal(room.RoomId, state.Room.RoomId);
            Assert.Equal(alice.UserId, state.Room.HostUserId);
        }
    }

    [Fact]
    public async Task QuickMatch_PairsTwoRandomPlayersIntoOneRoom()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        await alice.SendAsync(new QuickMatchMessage(alice.Token));
        Assert.Equal(PacketType.QuickMatch, (await alice.ExpectAsync<AckMessage>()).RequestType);

        await bob.SendAsync(new QuickMatchMessage(bob.Token));

        var aliceRoom = await alice.WaitForAsync<RoomStateMessage>();
        var bobRoom = await bob.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
        Assert.Equal(aliceRoom.Room.RoomId, bobRoom.Room.RoomId);
        Assert.Equal(["Alice", "Bob"], bobRoom.Players.Select(p => p.Login).Order());

        // Быстрая игра стартует сама.
        await alice.WaitForAsync<GameCountdownMessage>();
        await bob.WaitForAsync<RaceStartedMessage>();
    }

    [Fact]
    public async Task QuickMatch_PairsPlayersWhoChoseTheSameTrack()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        using var carol = await TestClient.ConnectAndRegisterAsync(server, "Carol");

        await alice.SendAsync(new QuickMatchMessage(alice.Token, Track.Forest));
        Assert.Equal(PacketType.QuickMatch, (await alice.ExpectAsync<AckMessage>()).RequestType);
        await bob.SendAsync(new QuickMatchMessage(bob.Token, Track.Suburbs));
        Assert.Equal(PacketType.QuickMatch, (await bob.ExpectAsync<AckMessage>()).RequestType);

        await carol.SendAsync(new QuickMatchMessage(carol.Token, Track.Forest));
        var room = await carol.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
        Assert.Equal(Track.Forest, room.Room.Track);
        Assert.Equal(["Alice", "Carol"], room.Players.Select(p => p.Login).Order());
    }

    [Fact]
    public async Task SetRoomTrack_OnlyHostCanChangeTrackBeforeStart()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await bob.SendAsync(new SetRoomTrackMessage(bob.Token, Track.Forest));
        Assert.Equal(ErrorCode.NotRoomHost, (await bob.WaitForAsync<ErrorMessage>()).Code);

        var timestamp = 0L;
        foreach (var track in new[] { Track.Forest, Track.Suburbs })
        {
            await alice.SendAsync(new SetRoomTrackMessage(alice.Token, track));
            foreach (var client in new[] { alice, bob })
            {
                var state = await client.WaitForAsync<RoomStateMessage>(s => s.Room.Track == track);
                Assert.Equal(2, state.Players.Count);
                await client.SendAsync(new PingMessage(++timestamp));
                await client.WaitForAsync<PongMessage>(p => p.Timestamp == timestamp);
            }
        }

        await alice.SendAsync(new StartGameMessage(alice.Token));
        await alice.WaitForAsync<GameCountdownMessage>();
        await alice.SendAsync(new SetRoomTrackMessage(alice.Token, Track.Forest));
        Assert.Equal(ErrorCode.InvalidRoomState, (await alice.WaitForAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task QuickMatch_CanBeCancelled()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        await alice.SendAsync(new QuickMatchMessage(alice.Token));
        await alice.ExpectAsync<AckMessage>();
        await alice.SendAsync(new QuickMatchMessage(alice.Token));
        Assert.Equal(ErrorCode.AlreadySearching, (await alice.ExpectAsync<ErrorMessage>()).Code);

        await alice.SendAsync(new CancelQuickMatchMessage(alice.Token));
        Assert.Equal(PacketType.CancelQuickMatch, (await alice.ExpectAsync<AckMessage>()).RequestType);
    }

    [Fact]
    public async Task FullRace_SavesScoresCoinsAndTopScores()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        var started = await alice.WaitForAsync<RaceStartedMessage>();
        await bob.WaitForAsync<RaceStartedMessage>();

        // Alice едет сразу, Bob — только когда она уже финишировала: победитель известен заранее.
        await using (alice.StartDriving())
        await using (bob.StartDriving(RaceInput.None)) // стоит на старте, но шлёт ввод, как настоящий клиент
        {
            await RaceHelpers.WaitUntilFinishedAsync(alice);
        }

        await using (bob.StartDriving())
        {
            var finishedTask = RaceHelpers.WaitUntilFinishedAsync(bob);
            var resultsTask = RaceHelpers.WaitForResultsAsync(alice);
            await Task.WhenAll(finishedTask, resultsTask);
            var finished = await finishedTask;
            var results = (await resultsTask).Results;

            // Сверяем места по времени, а очки — по времени и штрафам из финального снапшота.
            Assert.Equal([("Alice", 1, true), ("Bob", 2, true)], results.Select(r => (r.Login, r.Place, r.Finished)));
            Assert.True(results[0].RaceTimeMs < results[1].RaceTimeMs);
            var layout = TrackLayout.For(started.Track, started.TrackPieces);
            var obstacles = new RaceWorld(layout, started.Seed).Obstacles;
            foreach (var result in results)
            {
                var state = Assert.Single(finished.Racers, racer => racer.UserId == result.UserId).State;
                var penalty = obstacles.Where((_, index) => state.ObstacleHit[index])
                    .Sum(obstacle => layout.Obstacles[obstacle.Kind].ScorePenalty);
                Assert.Equal(Math.Max(RaceRules.MinRaceScore, RaceRules.ScoreFor(state.RaceTime) - penalty), result.Score);
            }
            // Bob стоит на старте, пока едет Alice, и его может догнать болид — его приз считаем отдельно
            static int Bolide(RaceResultEntry r) => r.BolideCaught ? RaceRules.BolidePrizeCoins : 0;
            // на счёт — только подобранные монеты и болид, за очки и победу монет нет
            static int Picked(RaceResultEntry r) => r.CoinsCollected * RaceRules.CoinValue + Bolide(r);
            Assert.Equal(Picked(results[0]), results[0].CoinsEarned);
            Assert.Equal(Picked(results[1]), results[1].CoinsEarned);

            await alice.WaitForAsync<AchievementUnlockedMessage>(message => message.Achievement.Code == AchievementCodes.Score1000);
            var profile = await RaceHelpers.SettledProfileAsync(alice, 500 + results[0].CoinsEarned);
            Assert.Equal((results[0].Score, 1, 1), (profile.BestScore, profile.RacesPlayed, profile.Wins));
            var unlocked = profile.Achievements.Select(a => a.Code).ToHashSet();
            Assert.Subset(unlocked, new HashSet<string> { AchievementCodes.FirstRace, AchievementCodes.FirstWin, AchievementCodes.Score1000 });
            var aliceState = Assert.Single(finished.Racers, racer => racer.UserId == alice.UserId).State;
            Assert.Equal(aliceState.Hits == 0, unlocked.Contains(AchievementCodes.NoTrafficHits));
            Assert.Equal(aliceState.Skids == 0, unlocked.Contains(AchievementCodes.NoSkids));

            await bob.SendAsync(new GetTopScoresMessage(bob.Token, 10));
            var top = (await bob.WaitForAsync<TopScoresMessage>()).Entries;
            Assert.Equivalent(results.Select(r => (r.Login, r.Score)), top.Select(e => (e.Login, e.Score)), strict: true);
            Assert.Equal(results.Select(r => r.Score).OrderDescending(), top.Select(e => e.Score));
        }
    }

    [Fact]
    public async Task TrackRecords_KeepFastestRunPerTrack()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        await alice.SendAsync(new GetTrackRecordsMessage(alice.Token));
        Assert.Empty((await alice.WaitForAsync<TrackRecordsMessage>()).Records);

        // Гонка 1 на «Лесу»: Alice финиширует сразу, Bob — позже, поэтому его время больше.
        await alice.SendAsync(new CreateRoomMessage(alice.Token, "forest", 2, false, Track.Forest));
        var room = (await alice.WaitForAsync<RoomStateMessage>()).Room;
        Assert.Equal(Track.Forest, room.Track);
        await bob.SendAsync(new JoinRoomMessage(bob.Token, room.RoomId));
        await alice.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        var started = await alice.WaitForAsync<RaceStartedMessage>();
        Assert.Equal(Track.Forest, started.Track);
        await bob.WaitForAsync<RaceStartedMessage>();

        await using (alice.StartDriving())
        await using (bob.StartDriving(RaceInput.None)) // стоит на старте, но шлёт ввод, как настоящий клиент
        {
            await RaceHelpers.WaitUntilFinishedAsync(alice);
        }

        int aliceTime;
        await using (bob.StartDriving())
        {
            var results = (await alice.WaitForAsync<RaceResultsMessage>()).Results;
            aliceTime = results.Single(r => r.Login == "Alice").RaceTimeMs;
            var bobTime = results.Single(r => r.Login == "Bob").RaceTimeMs;
            Assert.True(bobTime > aliceTime);
        }

        // Рекорд трассы — самое быстрое время.
        await bob.SendAsync(new GetTrackRecordsMessage(bob.Token));
        var record = Assert.Single((await bob.WaitForAsync<TrackRecordsMessage>()).Records);
        Assert.Equal((Track.Forest, "Alice", aliceTime), (record.Track, record.Login, record.RaceTimeMs));
    }

    [Fact]
    public async Task CreateRoom_WithUnknownTrack_IsRejected()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "x", 2, false, (Track)0));
        Assert.Equal(ErrorCode.InvalidRoomSettings, (await alice.ExpectAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task Kick_ByHost_RemovesPlayer_AndTheyCannotRejoinPrivateRoomWithoutInvite()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await FriendsTests.MakeFriendsAsync(alice, bob);

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "team", 4, IsPrivate: true));
        var room = (await alice.WaitForAsync<RoomStateMessage>()).Room;
        await alice.SendAsync(new InviteToRoomMessage(alice.Token, "Bob"));
        await alice.WaitForAsync<AckMessage>(a => a.RequestType == PacketType.InviteToRoom); // приглашение обработано
        await bob.SendAsync(new JoinRoomMessage(bob.Token, room.RoomId));
        await alice.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
        await bob.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);

        await alice.SendAsync(new KickFromRoomMessage(alice.Token, bob.UserId));

        // Сначала хозяину приходит обновлённое состояние комнаты, затем подтверждение (WaitFor пропускает лишнее).
        await alice.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 1);
        Assert.Equal(PacketType.KickFromRoom, (await alice.WaitForAsync<AckMessage>()).RequestType);
        var left = await bob.WaitForAsync<RoomLeftMessage>();
        Assert.Equal(room.RoomId, left.RoomId);
        Assert.Contains("удалил", left.Reason);

        await bob.SendAsync(new JoinRoomMessage(bob.Token, room.RoomId));
        Assert.Equal(ErrorCode.RoomAccessDenied, (await bob.WaitForAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task Kick_IsOnlyForHost_AndOnlyForPlayersInTheRoom()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        using var carol = await TestClient.ConnectAndRegisterAsync(server, "Carol");

        var room = await PutIntoOneRoomAsync(alice, bob);

        await bob.SendAsync(new KickFromRoomMessage(bob.Token, alice.UserId)); // не хозяин
        Assert.Equal(ErrorCode.NotRoomHost, (await bob.WaitForAsync<ErrorMessage>()).Code);

        await alice.SendAsync(new KickFromRoomMessage(alice.Token, alice.UserId)); // себя
        Assert.Equal(ErrorCode.InvalidRoomState, (await alice.WaitForAsync<ErrorMessage>()).Code);

        await alice.SendAsync(new KickFromRoomMessage(alice.Token, carol.UserId)); // не в комнате
        Assert.Equal(ErrorCode.NotInRoom, (await alice.WaitForAsync<ErrorMessage>()).Code);

        await carol.SendAsync(new KickFromRoomMessage(carol.Token, bob.UserId)); // сам не в комнате
        Assert.Equal(ErrorCode.NotInRoom, (await carol.WaitForAsync<ErrorMessage>()).Code);

        // Во время гонки удалять нельзя.
        await alice.SendAsync(new StartGameMessage(alice.Token));
        await alice.WaitForAsync<RaceStartedMessage>();
        await alice.SendAsync(new KickFromRoomMessage(alice.Token, bob.UserId));
        Assert.Equal(ErrorCode.InvalidRoomState, (await alice.WaitForAsync<ErrorMessage>()).Code);
        Assert.Equal(room.RoomId, (await alice.WaitForAsync<RoomStateMessage>()).Room.RoomId);
    }

    [Fact]
    public async Task TwoRooms_RaceAtTheSameTime()
    {
        await using var server = await TestServer.StartAsync();
        var games = server.Services.GetRequiredService<GameManager>();
        var players = new List<TestClient>();
        try
        {
            foreach (var login in new[] { "RacerA1", "RacerA2", "RacerB1", "RacerB2" })
            {
                players.Add(await TestClient.ConnectAndRegisterAsync(server, login));
            }

            await PutIntoOneRoomAsync(players[0], players[1]);
            await PutIntoOneRoomAsync(players[2], players[3]);
            Assert.Equal(2, games.RoomCount);

            // Обе комнаты стартуют и одновременно находятся в гонке.
            await players[0].SendAsync(new StartGameMessage(players[0].Token));
            await players[2].SendAsync(new StartGameMessage(players[2].Token));
            var started = await Task.WhenAll(players.Select(p => p.WaitForAsync<RaceStartedMessage>()));
            Assert.Equal(2, started.Select(s => s.RoomId).Distinct().Count());

            var rooms = started.Select(s => games.FindRoom(s.RoomId)!).Distinct().ToList();
            Assert.All(rooms, r => Assert.Equal(RoomStatus.Racing, r.GetInfo().Status));

            // У каждой комнаты свой работающий игровой цикл.
            var ticksBefore = rooms.Select(r => r.Ticks).ToList();
            await Task.Delay(200);
            Assert.All(rooms.Zip(ticksBefore), x => Assert.True(x.First.Ticks > x.Second));

            // Каждая комната ведёт свой заезд и подводит свои итоги независимо.
            var drivers = players.Select(p => p.StartDriving()).ToList();
            var results = await Task.WhenAll(players.Select(p => p.WaitForAsync<RaceResultsMessage>()));
            foreach (var driver in drivers)
            {
                await driver.DisposeAsync();
            }

            Assert.Equal(["RacerA1", "RacerA2"], results[0].Results.Select(r => r.Login).Order());
            Assert.Equal(["RacerB1", "RacerB2"], results[2].Results.Select(r => r.Login).Order());
            Assert.All(results, r => Assert.All(r.Results, entry => Assert.True(entry.Finished)));
        }
        finally
        {
            players.ForEach(p => p.Dispose());
        }
    }

    [Fact]
    public async Task StartGame_RequiresHostAndTwoPlayers_WhenBotsAreOff()
    {
        await using var server = await TestServer.StartAsync(configureGame: o => o.BotsEnabled = false);
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        var room = await CreateRoomAsync(alice, "solo", 2);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        Assert.Equal(ErrorCode.NotEnoughPlayers, (await alice.WaitForAsync<ErrorMessage>()).Code);

        await bob.SendAsync(new JoinRoomMessage(bob.Token, room.RoomId));
        await bob.WaitForAsync<RoomStateMessage>();
        await bob.SendAsync(new StartGameMessage(bob.Token));
        Assert.Equal(ErrorCode.NotRoomHost, (await bob.WaitForAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task FullRoom_RejectsThirdPlayer()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        using var carol = await TestClient.ConnectAndRegisterAsync(server, "Carol");
        var room = await PutIntoOneRoomAsync(alice, bob);

        await carol.SendAsync(new JoinRoomMessage(carol.Token, room.RoomId));
        Assert.Equal(ErrorCode.RoomFull, (await carol.WaitForAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task HostLeaving_PassesHostAndEmptyRoomIsClosed()
    {
        await using var server = await TestServer.StartAsync();
        var games = server.Services.GetRequiredService<GameManager>();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new LeaveRoomMessage(alice.Token));
        await alice.WaitForAsync<RoomLeftMessage>();
        var state = await bob.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 1);
        Assert.Equal(bob.UserId, state.Room.HostUserId);

        // Последний игрок отключился — комната удаляется.
        bob.Dispose();
        await server.WaitForClientsAsync(1);
        Assert.Equal(0, games.RoomCount);
    }

    [Fact]
    public async Task OpponentDisconnectDuringRace_StillProducesResults()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        await alice.WaitForAsync<RaceStartedMessage>();
        bob.Connection.Abort();

        await using (alice.StartDriving())
        {
            var result = Assert.Single((await alice.WaitForAsync<RaceResultsMessage>()).Results);
            Assert.Equal(("Alice", 1, true), (result.Login, result.Place, result.Finished));
        }
    }

    private static async Task<RoomInfo> CreateRoomAsync(TestClient host, string name, byte maxPlayers, bool isPrivate = false)
    {
        await host.SendAsync(new CreateRoomMessage(host.Token, name, maxPlayers, isPrivate));
        return (await host.WaitForAsync<RoomStateMessage>()).Room;
    }

    /// <summary>Хост создаёт комнату на двоих, второй входит. Оба получают состояние с двумя игроками.</summary>
    private static async Task<RoomInfo> PutIntoOneRoomAsync(TestClient host, TestClient guest)
    {
        var room = await CreateRoomAsync(host, $"room-{host.UserId}", 2);
        await guest.SendAsync(new JoinRoomMessage(guest.Token, room.RoomId));
        await host.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
        await guest.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
        return room;
    }
}
