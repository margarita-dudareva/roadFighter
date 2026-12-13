using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

public class RaceWatchingTests
{
    [Fact]
    public async Task WatchQuickMatchWithBot_JoinsInProgressAndReceivesResults()
    {
        await using var server = await TestServer.StartAsync(
            configureServer: options => options.ClientTimeout = TimeSpan.FromSeconds(10),
            configureGame: options => options.QuickMatchBotDelay = TimeSpan.FromMilliseconds(100));
        using var driver = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var viewer = await TestClient.ConnectAndRegisterAsync(server, "Viewer");
        using var leavingViewer = await TestClient.ConnectAndRegisterAsync(server, "LeavingViewer");
        await driver.SendAsync(new QuickMatchMessage(driver.Token, Track.Beach));
        var started = await driver.WaitForAsync<RaceStartedMessage>();
        await driver.WaitForAsync<RaceSnapshotMessage>(snapshot => snapshot.Tick >= 4);

        await viewer.SendAsync(new GetLiveRacesMessage(viewer.Token));
        var liveRace = Assert.Single((await viewer.ExpectAsync<LiveRacesMessage>()).Races);
        Assert.Equal((started.RoomId, Track.Beach), (liveRace.RoomId, liveRace.Track));
        Assert.Equal(["Alice", "Бот"], liveRace.Logins);

        var initial = await WatchAsync(viewer, started);
        Assert.True(initial.Tick >= 4);
        Assert.Equal(started.Participants.Select(p => p.UserId), initial.Racers.Select(p => p.UserId));
        await WatchAsync(leavingViewer, started);
        await leavingViewer.SendAsync(new StopWatchingRaceMessage(leavingViewer.Token, started.RoomId));
        await leavingViewer.SendAsync(new EchoMessage("stopped"));
        await leavingViewer.WaitForAsync<EchoMessage>();

        var gas = new RaceInput(Throttle: true, Brake: false, Steer: 0).Pack();
        await viewer.SendAsync(new PlayerInputMessage(viewer.Token, 1, [gas]));
        var next = await viewer.WaitForAsync<RaceSnapshotMessage>(snapshot => snapshot.Tick >= initial.Tick + 10);
        Assert.Equal(0, next.Racers.Single(racer => racer.UserId == driver.UserId).LastInputSeq);

        await using (driver.StartDriving())
        {
            var results = await viewer.WaitForAsync<RaceResultsMessage>();
            Assert.Equal(started.RoomId, results.RoomId);
            Assert.Equal(started.Participants.Select(p => p.UserId).Order(), results.Results.Select(p => p.UserId).Order());
        }

        await leavingViewer.SendAsync(new GetLiveRacesMessage(leavingViewer.Token));
        Assert.Empty((await leavingViewer.ExpectAsync<LiveRacesMessage>()).Races);
        await viewer.SendAsync(new GetProfileMessage(viewer.Token));
        var profile = await viewer.ExpectAsync<ProfileMessage>();
        Assert.Equal(0, profile.RacesPlayed);
        Assert.Equal(500, profile.Coins);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WatchRace_RespectsPrivacyAndEndsWhenRoomCloses(bool isPrivate)
    {
        await using var server = await TestServer.StartAsync();
        using var driver = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var viewer = await TestClient.ConnectAndRegisterAsync(server, "Viewer");
        await driver.SendAsync(new CreateRoomMessage(driver.Token, "Команда", 2, isPrivate));
        var waiting = await driver.WaitForAsync<RoomStateMessage>();
        await viewer.SendAsync(new GetLiveRacesMessage(viewer.Token));
        Assert.Empty((await viewer.ExpectAsync<LiveRacesMessage>()).Races);

        await driver.SendAsync(new StartGameMessage(driver.Token));
        var started = await driver.WaitForAsync<RaceStartedMessage>();
        Assert.Equal(waiting.Room.RoomId, started.RoomId);
        if (isPrivate)
        {
            await viewer.SendAsync(new GetLiveRacesMessage(viewer.Token));
            Assert.Empty((await viewer.ExpectAsync<LiveRacesMessage>()).Races);
            await viewer.SendAsync(new WatchRaceMessage(viewer.Token, started.RoomId));
            Assert.False((await viewer.ExpectAsync<RaceWatchStatusMessage>()).Accepted);
            return;
        }

        await WatchAsync(viewer, started);
        await driver.SendAsync(new LeaveRoomMessage(driver.Token));
        var ended = await viewer.WaitForAsync<RaceWatchStatusMessage>();
        Assert.Equal((started.RoomId, false, "Заезд прерван."), (ended.RoomId, ended.Accepted, ended.Message));
    }

    private static async Task<RaceSnapshotMessage> WatchAsync(TestClient viewer, RaceStartedMessage started)
    {
        await viewer.SendAsync(new WatchRaceMessage(viewer.Token, started.RoomId));
        var status = await viewer.ExpectAsync<RaceWatchStatusMessage>();
        Assert.Equal((started.RoomId, true), (status.RoomId, status.Accepted));
        Assert.Equivalent(started, await viewer.ExpectAsync<RaceStartedMessage>(), strict: true);
        return await viewer.ExpectAsync<RaceSnapshotMessage>();
    }
}
