using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Framing;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>Задачи 1.1 и 1.2: многопоточный приём клиентов и фрейминг поверх реального TCP.</summary>
public class TcpServerTests
{
    [Fact]
    public async Task MultipleClients_ConnectConcurrently_AndAreServedIndependently()
    {
        await using var server = await TestServer.StartAsync();
        const int clientCount = 5;

        var results = await Task.WhenAll(Enumerable.Range(1, clientCount)
            .Select(i => TestClient.ConnectAndHelloAsync(server)));
        try
        {
            Assert.Equal(clientCount, results.Select(r => r.Welcome.SessionId).Distinct().Count());
            await server.WaitForClientsAsync(clientCount);

            // Каждый получает именно свой echo, параллельно с остальными.
            await Task.WhenAll(results.Select(async (r, i) =>
            {
                await r.Client.SendAsync(new EchoMessage($"echo-{i}"));
                var echo = await r.Client.ExpectAsync<EchoMessage>();
                Assert.Equal($"echo-{i}", echo.Text);
            }));
        }
        finally
        {
            foreach (var (client, _) in results)
            {
                client.Dispose();
            }
        }
    }

    [Fact]
    public async Task Chat_IsBroadcastToAllSignedInClients()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        using var bob = await TestClient.ConnectAndRegisterAsync(server, "Bob");
        using var carol = await TestClient.ConnectAndRegisterAsync(server, "Carol");

        await alice.SendAsync(new ChatMessage(alice.Token, "всем привет"));

        foreach (var client in new[] { alice, bob, carol })
        {
            var chat = await client.WaitForAsync<ChatBroadcastMessage>();
            Assert.Equal(new ChatBroadcastMessage(alice.UserId, "Alice", "всем привет"), chat);
        }
    }

    [Fact]
    public async Task CoalescedAndFragmentedFrames_AreDecodedInOrder()
    {
        await using var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            static byte[] Frame(string text) => FrameEncoder.Encode(MessageSerializer.Serialize(new EchoMessage(text)));

            // Три кадра одним Send — склейка.
            await client.Connection.SendRawAsync((byte[])[.. Frame("a"), .. Frame("b"), .. Frame("c")]);

            // Один кадр по байту — разрыв.
            var slow = Frame("slow");
            for (var i = 0; i < slow.Length; i++)
            {
                await client.Connection.SendRawAsync(slow.AsMemory(i, 1));
                await Task.Delay(5);
            }

            foreach (var expected in new[] { "a", "b", "c", "slow" })
            {
                Assert.Equal(expected, (await client.ExpectAsync<EchoMessage>()).Text);
            }
        }
    }

    [Fact]
    public async Task MessageBeforeHello_ReturnsHandshakeRequired()
    {
        await using var server = await TestServer.StartAsync();
        using var client = await TestClient.ConnectAsync(server);

        await client.SendAsync(new EchoMessage("hi"));

        var error = await client.ExpectAsync<ErrorMessage>();
        Assert.Equal(ErrorCode.HandshakeRequired, error.Code);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task UnsupportedProtocolVersion_IsRejectedAndDisconnected(int versionOffset)
    {
        await using var server = await TestServer.StartAsync();
        using var client = await TestClient.ConnectAsync(server);

        await client.SendAsync(new HelloMessage((ushort)(ProtocolConstants.Version + versionOffset)));

        var received = await client.ExpectClosedAsync();
        var error = Assert.IsType<ErrorMessage>(Assert.Single(received));
        Assert.Equal(ErrorCode.UnsupportedVersion, error.Code);
    }

    [Fact]
    public async Task ServerFull_RejectsExtraClient()
    {
        await using var server = await TestServer.StartAsync(o => o.MaxClients = 2);
        var (first, _) = await TestClient.ConnectAndHelloAsync(server);
        var (second, _) = await TestClient.ConnectAndHelloAsync(server);
        using (first)
        using (second)
        {
            using var third = await TestClient.ConnectAsync(server);

            var received = await third.ExpectClosedAsync();
            var error = Assert.IsType<ErrorMessage>(Assert.Single(received));
            Assert.Equal(ErrorCode.ServerFull, error.Code);
            Assert.Equal(2, server.ConnectedClients);
        }
    }

    [Fact]
    public async Task Stop_SendsDisconnectToConnectedClients()
    {
        var server = await TestServer.StartAsync();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server);
        using (client)
        {
            await server.StopAsync();

            var received = await client.ExpectClosedAsync();
            Assert.IsType<DisconnectMessage>(Assert.Single(received));
            Assert.Equal(0, server.ConnectedClients);
        }

        await server.DisposeAsync();
    }
}
