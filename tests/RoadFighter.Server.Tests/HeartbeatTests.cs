using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

/// <summary>Задача 1.3: ping/heartbeat и таймауты.</summary>
public class HeartbeatTests
{
    [Fact]
    public async Task Ping_IsAnsweredWithPongWithSameTimestamp()
    {
        await using var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            await client.SendAsync(new PingMessage(123456789));

            Assert.Equal(123456789, (await client.ExpectAsync<PongMessage>()).Timestamp);
        }
    }

    [Fact]
    public async Task Server_SendsPingsPeriodically()
    {
        await using var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var pings = 0;
            while (pings < 3)
            {
                var packet = await client.Connection.ReceiveAsync(cts.Token);
                Assert.NotNull(packet);
                if (MessageSerializer.Deserialize(packet.Value) is PingMessage ping)
                {
                    pings++;
                    await client.SendAsync(new PongMessage(ping.Timestamp));
                }
            }
        }
    }

    [Fact]
    public async Task RespondingClient_StaysConnectedLongerThanTimeout()
    {
        await using var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            // Слушаем втрое дольше таймаута, отвечая на Ping: сервер не должен закрыть соединение.
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1800));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                while (true)
                {
                    var packet = await client.Connection.ReceiveAsync(cts.Token);
                    Assert.NotNull(packet);
                    if (MessageSerializer.Deserialize(packet.Value) is PingMessage ping)
                    {
                        await client.SendAsync(new PongMessage(ping.Timestamp));
                    }
                }
            });

            Assert.Equal(1, server.ConnectedClients);
        }
    }

    [Fact]
    public async Task SilentClient_IsDisconnectedByHeartbeatTimeout()
    {
        await using var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            client.AutoPong = false;

            var received = await client.ExpectClosedAsync();

            var disconnect = Assert.IsType<DisconnectMessage>(Assert.Single(received));
            Assert.Equal("Heartbeat timeout", disconnect.Reason);
            await server.WaitForClientsAsync(0);
        }
    }

    [Fact]
    public async Task ClientWithoutHello_IsDisconnectedAfterHandshakeTimeout()
    {
        await using var server = await TestServer.StartAsync();
        using var client = await TestClient.ConnectAsync(server);

        // Даже отвечая на Ping, без Hello клиент не должен висеть вечно.
        var received = await client.ExpectClosedAsync();

        var disconnect = Assert.IsType<DisconnectMessage>(Assert.Single(received));
        Assert.Equal("Handshake timeout", disconnect.Reason);
    }
}
