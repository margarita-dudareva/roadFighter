using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

public class WolfChaseTests
{
    [Fact]
    public async Task Server_SendsChaseOutcomeToPlayersAndSpectators()
    {
        await using var server = await TestServer.StartAsync(configureGame: options =>
        {
            options.RaceTimeLimit = TimeSpan.FromSeconds(1);
            options.TickInterval = TimeSpan.FromMilliseconds(4);
        });
        using var player = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var viewer = await TestClient.ConnectAndRegisterAsync(server, "Viewer");
        // погоня открывается после пяти других трасс; эти заезды попадут в статистику — запоминаем её до погони
        await RaceHelpers.FinishTracksAsync(server, player);
        await player.SendAsync(new GetProfileMessage(player.Token));
        var before = await player.WaitForAsync<ProfileMessage>();
        await player.SendAsync(new CreateRoomMessage(player.Token, "Погоня", 2, false, Track.Countryside));
        await player.WaitForAsync<RoomStateMessage>();
        await player.SendAsync(new StartGameMessage(player.Token));
        var started = await player.WaitForAsync<RaceStartedMessage>();
        Assert.Equal(0, started.TimeLimitSeconds);
        Assert.Contains(started.Participants, participant => participant.IsBot);
        await viewer.SendAsync(new WatchRaceMessage(viewer.Token, started.RoomId));
        Assert.True((await viewer.ExpectAsync<RaceWatchStatusMessage>()).Accepted);
        await viewer.ExpectAsync<RaceStartedMessage>();
        await viewer.ExpectAsync<RaceSnapshotMessage>();
        bool caught;
        await using (player.StartDriving())
        {
            var finalSnapshots = await Task.WhenAll(FinalSnapshot(player), FinalSnapshot(viewer));
            caught = finalSnapshots[0].Chase!.Value.Caught;
            Assert.Equal(finalSnapshots[0].Chase, finalSnapshots[1].Chase);
            Assert.All(finalSnapshots[0].Racers, racer =>
            {
                Assert.Equal(!caught, racer.State.Finished);
                Assert.True(racer.State.RaceTime > 1);
            });
            var results = await Task.WhenAll(player.WaitForAsync<RaceResultsMessage>(), viewer.WaitForAsync<RaceResultsMessage>());
            Assert.Equivalent(results[0], results[1], strict: true);
            Assert.All(results[0].Results, result => Assert.Equal(!caught, result.Finished));
            var own = Assert.Single(results[0].Results, result => result.UserId == player.UserId);
            // за погоню — очки (если не поймали); пойманный по пути болид — отдельный приз в любом случае
            var bolidePrize = own.BolideCaught ? RaceRules.BolidePrizeCoins : 0;
            Assert.Equal((caught ? 0 : own.Score / 10) + bolidePrize, own.CoinsEarned);
        }

        await player.SendAsync(new GetProfileMessage(player.Token));
        var profile = await player.WaitForAsync<ProfileMessage>();
        Assert.Equal(before.RacesPlayed + (caught ? 0 : 1), profile.RacesPlayed);
        Assert.Equal(before.Wins, profile.Wins);
    }

    private static Task<RaceSnapshotMessage> FinalSnapshot(TestClient client) =>
        client.WaitForAsync<RaceSnapshotMessage>(snapshot => snapshot.Chase is { Caught: true } or { Hits: 20 },
            timeout: TimeSpan.FromSeconds(20));
}
