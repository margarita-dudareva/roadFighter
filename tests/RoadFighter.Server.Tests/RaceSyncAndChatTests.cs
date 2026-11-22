using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>Чат комнаты, общий seed заезда, ввод игроков и снапшоты сервера (протокол v6).</summary>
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
    public async Task PlayerInput_OutsideRace_IsIgnoredSilently()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        // До старта ввод никуда не идёт и ошибок не вызывает (он приходит 30 раз в секунду).
        await alice.SendAsync(new PlayerInputMessage(alice.Token, 1, [new RaceInput(true, false, 0).Pack()]));
        await alice.SendAsync(new RoomChatMessage(alice.Token, "метка"));
        Assert.DoesNotContain(await ReceiveUntilChatAsync(alice), m => m is ErrorMessage or RaceSnapshotMessage);
    }

    [Fact]
    public async Task Server_MovesOnlyTheCarWhoseOwnerSendsInput_AndBroadcastsSnapshotsToEveryone()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        var started = await alice.WaitForAsync<RaceStartedMessage>();
        Assert.Equal(RaceRules.TickRate, started.TickRate);
        Assert.Equal([alice.UserId, bob.UserId], started.Participants.Select(p => p.UserId));
        await bob.WaitForAsync<RaceStartedMessage>();

        await using (alice.StartDriving())
        await using (bob.StartDriving(RaceInput.None)) // стоит на старте, но шлёт ввод, как настоящий клиент
        {
            // Bob видит снапшоты с обеими машинами: Alice едет (её ввод «газ» применён), Bob без газа стоит на старте.
            var snapshot = await bob.WaitForAsync<RaceSnapshotMessage>(s => s.Racers.Single(r => r.UserId == alice.UserId).State.Distance > 100);
            var aliceCar = snapshot.Racers.Single(r => r.UserId == alice.UserId);
            var bobCar = snapshot.Racers.Single(r => r.UserId == bob.UserId);
            Assert.True(aliceCar.LastInputSeq > 0);
            Assert.True(bobCar.LastInputSeq > 0);
            Assert.Equal((0f, 0f), (bobCar.State.Distance, bobCar.State.Speed));
        }
    }

    [Fact]
    public async Task Client_CannotSpeedUpItsCar_ByFloodingInputs()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        await PutIntoOneRoomAsync(alice, bob);

        await alice.SendAsync(new StartGameMessage(alice.Token));
        await alice.WaitForAsync<RaceStartedMessage>();

        // Пачки по 16 вводов «газ» с номерами, убегающими далеко вперёд, и слишком большой пакет.
        var gas = new RaceInput(true, false, 0).Pack();
        for (var i = 0; i < 20; i++)
        {
            await alice.SendAsync(new PlayerInputMessage(alice.Token, 1 + i * 1000, Enumerable.Repeat(gas, PlayerInputMessage.MaxInputs).ToArray()));
        }
        await alice.SendAsync(new PlayerInputMessage(alice.Token, 1_000_000, Enumerable.Repeat(gas, PlayerInputMessage.MaxInputs + 1).ToArray()));

        // Сервер применяет не больше одного ввода за тик и считает физику сам: быстрее, чем позволяет машина, не уехать.
        for (var i = 0; i < 30; i++)
        {
            var snapshot = await alice.WaitForAsync<RaceSnapshotMessage>();
            var car = snapshot.Racers.Single(r => r.UserId == alice.UserId).State;
            Assert.True(car.Speed <= CarStats.Base.MaxSpeed);
            Assert.True(car.Distance <= CarStats.Base.MaxSpeed * snapshot.Tick * RaceRules.TickSeconds + 1);
        }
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
