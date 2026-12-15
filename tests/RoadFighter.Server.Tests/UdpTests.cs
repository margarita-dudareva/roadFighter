using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

/// <summary>UDP параллельно TCP: ввод и снапшоты — датаграммами, всё остальное и запасной путь — TCP.</summary>
public class UdpTests
{
    [Fact]
    public async Task UdpHello_WithWrongToken_IsIgnored()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var udp = new UdpTestChannel(server);

        await udp.SendAsync(new UdpHelloMessage("чужой токен", Confirmed: false));
        Assert.Null(await udp.TryReceiveAsync<UdpWelcomeMessage>(TimeSpan.FromMilliseconds(400)));

        await udp.SendAsync(new UdpHelloMessage(alice.Token, Confirmed: false));
        Assert.NotNull(await udp.TryReceiveAsync<UdpWelcomeMessage>(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task Race_InputAndSnapshotsGoOverUdp()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var udp = new UdpTestChannel(server);
        await udp.BindAsync(alice.Token);

        // Ввод — только по UDP (как делает клиент, у которого UDP работает); он же держит привязку живой.
        using var stop = new CancellationTokenSource();
        var gas = new RaceInput(Throttle: true, Brake: false, Steer: 0).Pack();
        var driving = Task.Run(async () =>
        {
            for (var seq = 1; !stop.IsCancellationRequested; seq++)
            {
                await udp.SendAsync(new PlayerInputMessage(alice.Token, seq, [gas]));
                await Task.Delay(5);
            }
        });

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "udp", 2, IsPrivate: true));
        await alice.WaitForAsync<RoomStateMessage>();
        await alice.SendAsync(new StartGameMessage(alice.Token));
        await alice.WaitForAsync<RaceStartedMessage>();

        // Снапшот по UDP, в котором сервер уже применил ввод, присланный по UDP.
        var snapshot = await udp.TryReceiveAsync<RaceSnapshotMessage>(RaceHelpers.RaceTimeout,
            s => s.Racers.Any(r => r.UserId == alice.UserId && r.LastInputSeq > 0 && r.State.Distance > 0));
        Assert.NotNull(snapshot);

        // По TCP снапшоты не дублируются: до итогов заезда там только служебные сообщения.
        await alice.WaitForAsync<IMessage>(message =>
        {
            Assert.IsNotType<RaceSnapshotMessage>(message);
            return message is RaceResultsMessage;
        }, RaceHelpers.RaceTimeout);

        await stop.CancelAsync();
        await driving;
    }

    [Fact]
    public async Task Snapshots_FallBackToTcp_WhenUdpGoesSilent()
    {
        await using var server = await TestServer.StartAsync(configureServer: o => o.UdpTimeout = TimeSpan.FromMilliseconds(300));
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var udp = new UdpTestChannel(server);
        await udp.BindAsync(alice.Token);
        await Task.Delay(500); // UDP замолчал дольше UdpTimeout

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "tcp", 2, IsPrivate: true));
        await alice.WaitForAsync<RoomStateMessage>();
        await alice.SendAsync(new StartGameMessage(alice.Token));
        await alice.WaitForAsync<RaceStartedMessage>();

        await using (alice.StartDriving())
            await RaceHelpers.WaitUntilFinishedAsync(alice); // снапшоты пришли по TCP
    }
}
