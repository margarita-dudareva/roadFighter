using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>Друзья: добавление по логину, онлайн-статус, приглашение в комнату.</summary>
public class FriendsTests
{
    [Fact]
    public async Task AddFriend_ByLogin_IsMutualAndNotifiesFriend()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        await alice.SendAsync(new AddFriendMessage(alice.Token, "bob"));

        var added = await alice.WaitForAsync<FriendUpdateMessage>();
        Assert.Equal(new FriendInfo(bob.UserId, "Bob", IsOnline: true, RoomId: 0), added.Friend);

        var notified = await bob.WaitForAsync<FriendUpdateMessage>();
        Assert.Equal(new FriendInfo(alice.UserId, "Alice", IsOnline: true, RoomId: 0), notified.Friend);

        await bob.SendAsync(new GetFriendsMessage(bob.Token));
        var list = await bob.WaitForAsync<FriendListMessage>();
        Assert.Equal("Alice", Assert.Single(list.Friends).Login);

        // Достижение «первый друг» — обоим.
        await alice.WaitForAsync<AchievementUnlockedMessage>(a => a.Achievement.Code == AchievementCodes.FirstFriend);
    }

    [Theory]
    [InlineData("nobody", ErrorCode.UserNotFound)]
    [InlineData("ALICE", ErrorCode.CannotAddSelf)]
    public async Task AddFriend_InvalidTarget_IsRejected(string login, ErrorCode expected)
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        await alice.SendAsync(new AddFriendMessage(alice.Token, login));

        Assert.Equal(expected, (await alice.ExpectAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task AddFriend_Twice_ReturnsAlreadyFriends()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await MakeFriendsAsync(alice, bob);

        await bob.SendAsync(new AddFriendMessage(bob.Token, "Alice"));

        Assert.Equal(ErrorCode.AlreadyFriends, (await bob.WaitForAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task OnlineStatus_ChangesAreSentToFriends()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await MakeFriendsAsync(alice, bob);

        bob.Dispose();
        var offline = await alice.WaitForAsync<FriendUpdateMessage>(u => !u.Friend.IsOnline);
        Assert.Equal("Bob", offline.Friend.Login);

        await alice.SendAsync(new GetFriendsMessage(alice.Token));
        Assert.False(Assert.Single((await alice.WaitForAsync<FriendListMessage>()).Friends).IsOnline);

        var (bobAgain, _) = await TestClient.ConnectAndHelloAsync(server);
        using (bobAgain)
        {
            await bobAgain.LoginAsync("Bob");
            var online = await alice.WaitForAsync<FriendUpdateMessage>(u => u.Friend.IsOnline);
            Assert.Equal("Bob", online.Friend.Login);
        }
    }

    [Fact]
    public async Task OnlinePlayers_ListEveryoneOnlineExceptSelf_MarkingFriends()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        using var carol = await TestClient.ConnectAndRegisterAsync(server, "Carol");
        await MakeFriendsAsync(alice, bob);

        await alice.SendAsync(new GetOnlinePlayersMessage(alice.Token));
        var players = (await alice.WaitForAsync<OnlinePlayersMessage>()).Players;
        Assert.Equal([("Bob", true), ("Carol", false)], players.Select(p => (p.Login, p.IsFriend)));

        carol.Dispose(); // ушедший игрок пропадает из списка
        await server.WaitForClientsAsync(2);
        await alice.SendAsync(new GetOnlinePlayersMessage(alice.Token));
        Assert.Equal(["Bob"], (await alice.WaitForAsync<OnlinePlayersMessage>()).Players.Select(p => p.Login));
    }

    [Fact]
    public async Task FindPlayer_ByLoginOrId_ReturnsPlayerWithStatus()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");

        await alice.SendAsync(new FindPlayerMessage(alice.Token, "  bOb "));
        Assert.Equal(new PlayerFoundMessage(bob.UserId, "Bob", false, true), await alice.WaitForAsync<PlayerFoundMessage>());

        await alice.SendAsync(new FindPlayerMessage(alice.Token, bob.UserId.ToString()));
        Assert.Equal(bob.UserId, (await alice.WaitForAsync<PlayerFoundMessage>()).UserId);

        await MakeFriendsAsync(alice, bob);
        await alice.SendAsync(new FindPlayerMessage(alice.Token, "Bob"));
        Assert.True((await alice.WaitForAsync<PlayerFoundMessage>()).IsFriend);
    }

    [Theory]
    [InlineData("Nobody", ErrorCode.UserNotFound)]
    [InlineData("999999", ErrorCode.UserNotFound)]
    [InlineData("   ", ErrorCode.UserNotFound)]
    [InlineData("Alice", ErrorCode.CannotAddSelf)]
    public async Task FindPlayer_InvalidQuery_IsRejected(string query, ErrorCode expected)
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        await alice.SendAsync(new FindPlayerMessage(alice.Token, query));
        Assert.Equal(expected, (await alice.ExpectAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task Invite_ReachesFriend_AndOpensPrivateRoom()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await MakeFriendsAsync(alice, bob);

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "Только для своих", 2, IsPrivate: true));
        var room = (await alice.WaitForAsync<RoomStateMessage>()).Room;

        // Без приглашения в приватную комнату не пускают.
        await bob.SendAsync(new JoinRoomMessage(bob.Token, room.RoomId));
        Assert.Equal(ErrorCode.RoomAccessDenied, (await bob.WaitForAsync<ErrorMessage>()).Code);

        await alice.SendAsync(new InviteToRoomMessage(alice.Token, "Bob"));
        await alice.WaitForAsync<AckMessage>(a => a.RequestType == PacketType.InviteToRoom);

        var invite = await bob.WaitForAsync<RoomInviteMessage>();
        Assert.Equal(new RoomInviteMessage(room.RoomId, "Только для своих", alice.UserId, "Alice"), invite);

        await bob.SendAsync(new JoinRoomMessage(bob.Token, invite.RoomId));
        var state = await bob.WaitForAsync<RoomStateMessage>();
        Assert.Equal(room.RoomId, state.Room.RoomId);
        Assert.Equal(["Alice", "Bob"], state.Players.Select(p => p.Login));
    }

    [Fact]
    public async Task Invite_NonFriendOrOfflineFriend_IsRejected()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var stranger = await TestClient.ConnectAndRegisterAsync(server, "Stranger");
        var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await MakeFriendsAsync(alice, bob);
        bob.Dispose();
        await alice.WaitForAsync<FriendUpdateMessage>(u => !u.Friend.IsOnline);

        await alice.SendAsync(new InviteToRoomMessage(alice.Token, "Bob"));
        Assert.Equal(ErrorCode.NotInRoom, (await alice.WaitForAsync<ErrorMessage>()).Code);

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "", 2, false));
        await alice.WaitForAsync<RoomStateMessage>();

        await alice.SendAsync(new InviteToRoomMessage(alice.Token, "Stranger"));
        Assert.Equal(ErrorCode.NotFriends, (await alice.WaitForAsync<ErrorMessage>()).Code);

        await alice.SendAsync(new InviteToRoomMessage(alice.Token, "Bob"));
        Assert.Equal(ErrorCode.FriendOffline, (await alice.WaitForAsync<ErrorMessage>()).Code);
    }

    internal static async Task MakeFriendsAsync(TestClient first, TestClient second)
    {
        await first.SendAsync(new AddFriendMessage(first.Token, (await LoginOf(second)).Login));
        await first.WaitForAsync<FriendUpdateMessage>(u => u.Friend.UserId == second.UserId);
        await second.WaitForAsync<FriendUpdateMessage>(u => u.Friend.UserId == first.UserId);
    }

    private static async Task<ProfileMessage> LoginOf(TestClient client)
    {
        await client.SendAsync(new GetProfileMessage(client.Token));
        return await client.WaitForAsync<ProfileMessage>();
    }
}
