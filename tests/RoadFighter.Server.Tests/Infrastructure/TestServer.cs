using Microsoft.Extensions.Logging.Abstractions;
using RoadFighter.Server.Networking;

namespace RoadFighter.Server.Tests.Infrastructure;

internal static class TestServer
{
    /// <summary>Запускает сервер на свободном порту с короткими таймаутами, чтобы тесты шли быстро.</summary>
    public static TcpServer Start(Action<ServerOptions>? configure = null)
    {
        var options = new ServerOptions
        {
            BindAddress = "127.0.0.1",
            Port = 0,
            HeartbeatInterval = TimeSpan.FromMilliseconds(100),
            ClientTimeout = TimeSpan.FromMilliseconds(600),
            HandshakeTimeout = TimeSpan.FromMilliseconds(600),
            DisconnectDrainTimeout = TimeSpan.FromMilliseconds(500),
        };
        configure?.Invoke(options);

        var server = new TcpServer(options, NullLoggerFactory.Instance);
        server.Start();
        return server;
    }

    public static async Task WaitForClientsAsync(this TcpServer server, int expected, TimeSpan? timeout = null)
    {
        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(5));
        while (server.ConnectedClients != expected)
        {
            if (cts.IsCancellationRequested)
            {
                Assert.Fail($"Ожидалось {expected} клиентов, на сервере {server.ConnectedClients}.");
            }

            await Task.Delay(20, CancellationToken.None);
        }
    }
}
