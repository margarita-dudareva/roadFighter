using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>«Сельская местность» открывается после финиша на 5 других трассах; замок проверяет сервер.</summary>
public class CountrysideLockTests
{
    [Fact]
    public async Task Countryside_IsLockedUntilFiveOtherTracksFinished()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "chase", 2, false, Track.Countryside));
        Assert.Equal(ErrorCode.TrackLocked, (await alice.WaitForAsync<ErrorMessage>()).Code);
        await alice.SendAsync(new QuickMatchMessage(alice.Token, Track.Countryside));
        Assert.Equal(ErrorCode.TrackLocked, (await alice.WaitForAsync<ErrorMessage>()).Code);

        // четыре трассы и повторный финиш на одной из них — ещё мало
        await RaceHelpers.FinishTracksAsync(server, alice, Track.Suburbs, Track.Forest, Track.Bridge, Track.Beach, Track.Suburbs);
        await alice.SendAsync(new CreateRoomMessage(alice.Token, "chase", 2, false, Track.Countryside));
        var stillLocked = await alice.WaitForAsync<ErrorMessage>();
        Assert.Equal(ErrorCode.TrackLocked, stillLocked.Code);
        Assert.Contains("осталось 1", stillLocked.Message);

        await RaceHelpers.FinishTracksAsync(server, alice, Track.Mountain);
        await alice.SendAsync(new CreateRoomMessage(alice.Token, "chase", 2, false, Track.Countryside));
        Assert.Equal(Track.Countryside, (await alice.WaitForAsync<RoomStateMessage>()).Room.Track);
    }

    [Fact]
    public async Task SetRoomTrack_ChecksHostProgress_ButFriendCanJoinUnlockedRoom()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        await bob.SendAsync(new CreateRoomMessage(bob.Token, "bob", 2, false));
        await bob.WaitForAsync<RoomStateMessage>();
        await bob.SendAsync(new SetRoomTrackMessage(bob.Token, Track.Countryside));
        Assert.Equal(ErrorCode.TrackLocked, (await bob.WaitForAsync<ErrorMessage>()).Code);
        await bob.SendAsync(new LeaveRoomMessage(bob.Token));

        await RaceHelpers.FinishTracksAsync(server, alice);
        await alice.SendAsync(new CreateRoomMessage(alice.Token, "alice", 2, false));
        var room = (await alice.WaitForAsync<RoomStateMessage>()).Room;
        await alice.SendAsync(new SetRoomTrackMessage(alice.Token, Track.Countryside));
        Assert.Equal(Track.Countryside, (await alice.WaitForAsync<RoomStateMessage>(s => s.Room.Track == Track.Countryside)).Room.Track);

        // у Боба замок, но в комнату подруги с открытой трассой он войти может
        await bob.SendAsync(new JoinRoomMessage(bob.Token, room.RoomId));
        Assert.Equal(Track.Countryside, (await bob.WaitForAsync<RoomStateMessage>(s => s.Room.RoomId == room.RoomId)).Room.Track);
    }

    [Fact]
    public async Task Profile_ListsFinishedTracks()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        await RaceHelpers.FinishTracksAsync(server, alice, Track.Beach, Track.Suburbs, Track.Beach);

        await alice.SendAsync(new GetProfileMessage(alice.Token));
        var profile = await alice.WaitForAsync<ProfileMessage>();
        Assert.Equal([Track.Suburbs, Track.Beach], profile.FinishedTracks);
        Assert.Equal(3, Tracks.TracksLeftToUnlock(profile.FinishedTracks));
        Assert.False(Tracks.IsUnlocked(Track.Countryside, profile.FinishedTracks));
    }
}
