using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests;

/// <summary>Задача 1.3: отвал или некорректное поведение клиента не роняет сервер и не мешает остальным.</summary>
public class DisconnectHandlingTests
{
    [Fact]
    public async Task AbruptDisconnect_DoesNotAffectOtherClients()
    {
        await using var server = TestServer.Start();
        var (crasher, _) = await TestClient.ConnectAndHelloAsync(server, "crasher");
        var (survivor, _) = await TestClient.ConnectAndHelloAsync(server, "survivor");
        using (survivor)
        {
            crasher.Connection.Abort(); // RST, без Disconnect
            await server.WaitForClientsAsync(1);

            await AssertEchoWorksAsync(survivor);

            // Сервер продолжает принимать новых клиентов.
            var (newcomer, _) = await TestClient.ConnectAndHelloAsync(server, "newcomer");
            using (newcomer)
            {
                await AssertEchoWorksAsync(newcomer);
            }
        }
    }

    [Fact]
    public async Task ClientDisconnectMessage_ClosesSessionGracefully()
    {
        await using var server = TestServer.Start();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server, "polite");
        using (client)
        {
            await client.SendAsync(new DisconnectMessage("bye"));

            Assert.Empty(await client.ExpectClosedAsync());
            await server.WaitForClientsAsync(0);
        }
    }

    [Fact]
    public async Task GarbageBytes_DisconnectOnlyTheOffender()
    {
        await using var server = TestServer.Start();
        var (offender, _) = await TestClient.ConnectAndHelloAsync(server, "offender");
        var (bystander, _) = await TestClient.ConnectAndHelloAsync(server, "bystander");
        using (offender)
        using (bystander)
        {
            // Заголовок с длиной 4 ГБ.
            await offender.Connection.SendRawAsync(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00 });

            var received = await offender.ExpectClosedAsync();
            var error = Assert.IsType<ErrorMessage>(Assert.Single(received));
            Assert.Equal(ErrorCode.ProtocolViolation, error.Code);

            await server.WaitForClientsAsync(1);
            await AssertEchoWorksAsync(bystander);
        }
    }

    [Fact]
    public async Task UnknownPacketType_DisconnectsWithProtocolViolation()
    {
        await using var server = TestServer.Start();
        var (client, _) = await TestClient.ConnectAndHelloAsync(server, "hacker");
        using (client)
        {
            await client.Connection.SendAsync(new Packet((PacketType)0x7FFF, new byte[] { 1, 2, 3 }));

            var received = await client.ExpectClosedAsync();
            Assert.Equal(ErrorCode.ProtocolViolation, Assert.IsType<ErrorMessage>(Assert.Single(received)).Code);
        }
    }

    [Fact]
    public async Task ManyClientsDroppingAtOnce_ServerStaysHealthy()
    {
        await using var server = TestServer.Start();
        var clients = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(i => TestClient.ConnectAndHelloAsync(server, $"bot{i}")));
        await server.WaitForClientsAsync(20);

        // Половина обрывается, половина уходит штатно.
        await Task.WhenAll(clients.Select(async (c, i) =>
        {
            if (i % 2 == 0)
            {
                c.Client.Connection.Abort();
            }
            else
            {
                await c.Client.SendAsync(new DisconnectMessage("bye"));
                c.Client.Dispose();
            }
        }));

        await server.WaitForClientsAsync(0);
        var (fresh, _) = await TestClient.ConnectAndHelloAsync(server, "fresh");
        using (fresh)
        {
            await AssertEchoWorksAsync(fresh);
        }
    }

    private static async Task AssertEchoWorksAsync(TestClient client)
    {
        await client.SendAsync(new EchoMessage("still alive"));
        Assert.Equal("still alive", (await client.ExpectAsync<EchoMessage>()).Text);
    }
}
