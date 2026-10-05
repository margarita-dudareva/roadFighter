using System.Net.Sockets;
using RoadFighter.Server.Networking;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests.Infrastructure;

/// <summary>Минимальный клиент для тестов поверх <see cref="PacketConnection"/>.</summary>
internal sealed class TestClient : IDisposable
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private TestClient(PacketConnection connection)
    {
        Connection = connection;
    }

    public PacketConnection Connection { get; }

    /// <summary>Отвечать ли автоматически Pong на Ping сервера (как настоящий клиент).</summary>
    public bool AutoPong { get; set; } = true;

    public static async Task<TestClient> ConnectAsync(TcpServer server)
    {
        var endPoint = server.LocalEndPoint;
        var connection = await PacketConnection.ConnectAsync(endPoint.Address.ToString(), endPoint.Port);
        return new TestClient(connection);
    }

    public static async Task<(TestClient Client, WelcomeMessage Welcome)> ConnectAndHelloAsync(TcpServer server, string name)
    {
        var client = await ConnectAsync(server);
        var welcome = await client.HelloAsync(name);
        return (client, welcome);
    }

    public async Task<WelcomeMessage> HelloAsync(string name)
    {
        await SendAsync(new HelloMessage(ProtocolConstants.Version, name));
        return await ExpectAsync<WelcomeMessage>();
    }

    public ValueTask SendAsync(IMessage message) => Connection.SendAsync(message);

    /// <summary>Следующее сообщение, кроме Ping (на него отвечаем, если <see cref="AutoPong"/>). null — соединение закрыто.</summary>
    public async Task<IMessage?> ReceiveAsync(TimeSpan? timeout = null)
    {
        using var cts = new CancellationTokenSource(timeout ?? DefaultTimeout);
        while (true)
        {
            var packet = await Connection.ReceiveAsync(cts.Token);
            if (packet is null)
            {
                return null;
            }

            var message = MessageSerializer.Deserialize(packet.Value);
            if (message is PingMessage ping)
            {
                if (AutoPong)
                {
                    await Connection.SendAsync(new PongMessage(ping.Timestamp), cts.Token);
                }

                continue;
            }

            return message;
        }
    }

    public async Task<T> ExpectAsync<T>(TimeSpan? timeout = null)
        where T : IMessage
    {
        var message = await ReceiveAsync(timeout);
        return Assert.IsType<T>(message);
    }

    /// <summary>Читает до закрытия соединения сервером и возвращает всё, что пришло перед этим.</summary>
    public async Task<List<IMessage>> ExpectClosedAsync(TimeSpan? timeout = null)
    {
        var received = new List<IMessage>();
        try
        {
            while (await ReceiveAsync(timeout) is { } message)
            {
                received.Add(message);
            }
        }
        catch (SocketException)
        {
            // Сервер мог закрыть соединение через RST — это тоже закрытие.
        }

        return received;
    }

    public void Dispose() => Connection.Dispose();
}
