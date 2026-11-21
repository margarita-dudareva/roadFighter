using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>Протокол v4: чат комнаты, общий seed заезда и пересылка состояния машин соперникам.</summary>
public class RaceSyncAndChatTests
{
    [Fact]
    public async Task RaceStarted_GivesBothPlayersTheSameSeed()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        var aliceStart = await alice.WaitForAsync<RaceStartedMessage>();
        var bobStart = await bob.WaitForAsync<RaceStartedMessage>();

        Assert.Equal(aliceStart.Seed, bobStart.Seed);
    }

    [Fact]
    public async Task PlayerState_IsRelayedToOpponent_OnlyDuringRace()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        // До старта состояние никуда не пересылается.
        await alice.SendAsync(new PlayerStateMessage(alice.Token, 10, 161, 50, RacerFlags.None));
        await alice.SendAsync(new RoomChatMessage(alice.Token, "метка"));
        Assert.DoesNotContain(await ReceiveUntilChatAsync(bob), m => m is OpponentStateMessage);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        await alice.WaitForAsync<RaceStartedMessage>();
        await bob.WaitForAsync<RaceStartedMessage>();

        await alice.SendAsync(new PlayerStateMessage(alice.Token, 1234.5f, 150.25f, 300, RacerFlags.Skidding | RacerFlags.Blinking));
        Assert.Equal(
            new OpponentStateMessage(alice.UserId, 1234.5f, 150.25f, 300, RacerFlags.Skidding | RacerFlags.Blinking),
            await bob.WaitForAsync<OpponentStateMessage>());

        // Бессмысленные числа отбрасываются молча; своё же состояние отправителю не возвращается.
        await alice.SendAsync(new PlayerStateMessage(alice.Token, float.NaN, 150, 300, RacerFlags.None));
        await alice.SendAsync(new RoomChatMessage(alice.Token, "метка"));
        Assert.DoesNotContain(await ReceiveUntilChatAsync(bob), m => m is OpponentStateMessage);
        Assert.DoesNotContain(await ReceiveUntilChatAsync(alice), m => m is OpponentStateMessage or ErrorMessage);
    }

    [Fact]
    public async Task RoomChat_GoesToRoomMembersOnly()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        using var carol = await TestClient.ConnectAndRegisterAsync(server, "Carol");
        var room = await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new RoomChatMessage(alice.Token, "  привет\nкоманда  "));

        var expected = new RoomChatBroadcastMessage(room.RoomId, alice.UserId, "Alice", "привет команда");
        Assert.Equal(expected, await alice.WaitForAsync<RoomChatBroadcastMessage>());
        Assert.Equal(expected, await bob.WaitForAsync<RoomChatBroadcastMessage>());

        // Carol не в комнате: чужой чат ей не приходит (следующее её сообщение — ответ на Echo),
        // а написать в чат комнаты она не может.
        await carol.SendAsync(new EchoMessage("эхо"));
        Assert.Equal(new EchoMessage("эхо"), await carol.ExpectAsync<EchoMessage>());
        await carol.SendAsync(new RoomChatMessage(carol.Token, "можно к вам?"));
        Assert.Equal(ErrorCode.NotInRoom, (await carol.ExpectAsync<ErrorMessage>()).Code);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("\n\t")]
    public async Task RoomChat_RejectsEmptyMessage(string text)
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new RoomChatMessage(alice.Token, text));
        Assert.Equal(ErrorCode.InvalidChatMessage, (await alice.WaitForAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task RoomChat_RejectsTooLongMessage()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new RoomChatMessage(alice.Token, new string('a', ProtocolConstants.MaxChatLength)));
        await alice.WaitForAsync<RoomChatBroadcastMessage>();

        await alice.SendAsync(new RoomChatMessage(alice.Token, new string('a', ProtocolConstants.MaxChatLength + 1)));
        Assert.Equal(ErrorCode.InvalidChatMessage, (await alice.WaitForAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task RoomChat_WorksDuringRace()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        await bob.WaitForAsync<RaceStartedMessage>();

        await bob.SendAsync(new RoomChatMessage(bob.Token, "обгоняю!"));
        Assert.Equal("обгоняю!", (await alice.WaitForAsync<RoomChatBroadcastMessage>()).Text);
    }

    /// <summary>Все сообщения клиента до первого сообщения чата комнаты (оно служит меткой «всё, что было раньше, уже пришло»).</summary>
    private static async Task<List<IMessage>> ReceiveUntilChatAsync(TestClient client)
    {
        var received = new List<IMessage>();
        while (await client.ReceiveAsync() is { } message)
        {
            if (message is RoomChatBroadcastMessage)
                return received;
            received.Add(message);
        }

        Assert.Fail("Соединение закрыто раньше, чем пришло сообщение чата.");
        return received;
    }

    private static async Task<RoomInfo> PutIntoOneRoomAsync(TestClient host, TestClient guest)
    {
        await host.SendAsync(new CreateRoomMessage(host.Token, $"room-{host.UserId}", 2, false));
        var room = (await host.WaitForAsync<RoomStateMessage>()).Room;
        await guest.SendAsync(new JoinRoomMessage(guest.Token, room.RoomId));
        await host.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
        await guest.WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
        return room;
    }
}
