using System.Net.Sockets;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Tests.Infrastructure;

/// <summary>Минимальный клиент для тестов поверх <see cref="PacketConnection"/>.</summary>
internal sealed class TestClient : IDisposable
{
    public const string DefaultPassword = "password123";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private TestClient(PacketConnection connection)
    {
        Connection = connection;
    }

    public PacketConnection Connection { get; }

    /// <summary>Отвечать ли автоматически Pong на Ping сервера (как настоящий клиент).</summary>
    public bool AutoPong { get; set; } = true;

    /// <summary>Токен после Register/Login.</summary>
    public string Token { get; private set; } = string.Empty;

    public long UserId { get; private set; }

    public static async Task<TestClient> ConnectAsync(TestServer server)
    {
        var endPoint = server.LocalEndPoint;
        var connection = await PacketConnection.ConnectAsync(endPoint.Address.ToString(), endPoint.Port);
        return new TestClient(connection);
    }

    public static async Task<(TestClient Client, WelcomeMessage Welcome)> ConnectAndHelloAsync(TestServer server)
    {
        var client = await ConnectAsync(server);
        var welcome = await client.HelloAsync();
        return (client, welcome);
    }

    /// <summary>Подключение + Hello + регистрация нового пользователя.</summary>
    public static async Task<TestClient> ConnectAndRegisterAsync(TestServer server, string login, string password = DefaultPassword)
    {
        var (client, _) = await ConnectAndHelloAsync(server);
        await client.RegisterAsync(login, password);
        return client;
    }

    public async Task<WelcomeMessage> HelloAsync()
    {
        await SendAsync(new HelloMessage(ProtocolConstants.Version));
        return await ExpectAsync<WelcomeMessage>();
    }

    public async Task<AuthSuccessMessage> RegisterAsync(string login, string password = DefaultPassword)
    {
        await SendAsync(new RegisterMessage(login, password));
        return Remember(await ExpectAsync<AuthSuccessMessage>());
    }

    public async Task<AuthSuccessMessage> LoginAsync(string login, string password = DefaultPassword)
    {
        await SendAsync(new LoginMessage(login, password));
        return Remember(await ExpectAsync<AuthSuccessMessage>());
    }

    public ValueTask SendAsync(IMessage message) => Connection.SendAsync(message);

    private int _inputSeq;

    /// <summary>
    /// Едет, как настоящий клиент: в фоне каждые несколько миллисекунд шлёт ввод (по умолчанию — газ в пол),
    /// пока результат не освободят. Читать сообщения при этом можно как обычно — отправка и приём независимы.
    /// </summary>
    public IAsyncDisposable StartDriving(RaceInput? input = null, TimeSpan? delay = null)
    {
        var bits = (input ?? new RaceInput(Throttle: true, Brake: false, Steer: 0)).Pack();
        var cts = new CancellationTokenSource();
        var loop = Task.Run(async () =>
        {
            try
            {
                if (delay is { } wait)
                {
                    await Task.Delay(wait, cts.Token);
                }

                while (!cts.IsCancellationRequested)
                {
                    await Connection.SendAsync(new PlayerInputMessage(Token, Interlocked.Increment(ref _inputSeq), [bits]), cts.Token);
                    await Task.Delay(5, cts.Token);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException or SocketException)
            {
                // остановили или соединение закрыто
            }
        });

        return new Driver(cts, loop);
    }

    private sealed class Driver(CancellationTokenSource cts, Task loop) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await cts.CancelAsync();
            await loop;
            cts.Dispose();
        }
    }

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

    /// <summary>Следующее сообщение обязано быть типа <typeparamref name="T"/>.</summary>
    public async Task<T> ExpectAsync<T>(TimeSpan? timeout = null)
        where T : IMessage
    {
        var message = await ReceiveAsync(timeout);
        return Assert.IsType<T>(message);
    }

    /// <summary>
    /// Ждёт сообщение типа <typeparamref name="T"/>, удовлетворяющее условию, пропуская остальные
    /// (сервер рассылает много push-уведомлений, порядок которых между собой не гарантирован).
    /// </summary>
    public async Task<T> WaitForAsync<T>(Func<T, bool>? predicate = null, TimeSpan? timeout = null)
        where T : IMessage
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (true)
        {
            var left = deadline - DateTime.UtcNow;
            Assert.True(left > TimeSpan.Zero, $"Не дождались {typeof(T).Name}.");

            var message = await ReceiveAsync(left);
            Assert.True(message is not null, $"Соединение закрыто, а {typeof(T).Name} так и не пришёл.");
            if (message is T typed && (predicate is null || predicate(typed)))
            {
                return typed;
            }

            Assert.False(message is ErrorMessage && typeof(T) != typeof(ErrorMessage), $"Вместо {typeof(T).Name} пришла ошибка: {message}");
        }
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

    private AuthSuccessMessage Remember(AuthSuccessMessage auth)
    {
        Token = auth.Token;
        UserId = auth.UserId;
        return auth;
    }
}
