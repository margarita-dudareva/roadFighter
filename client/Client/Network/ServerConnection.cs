using System.Net.Sockets;
using Avalonia.Threading;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client.Network;

/// <summary>
/// Как идут частые данные заезда (ввод и снапшоты). Вход, лобби, чат, магазин и итоги всегда идут по TCP.
/// </summary>
public enum NetworkMode
{
    /// <summary>По умолчанию: ввод и снапшоты по UDP, а если UDP не прошёл или замолчал — сами переходят на TCP.</summary>
    Mixed,
    /// <summary><c>--tcp</c> (или RF_NO_UDP=1): UDP не открывается, всё идёт по TCP.</summary>
    TcpOnly,
    /// <summary><c>--udp</c>: ввод и снапшоты только по UDP, без запасного TCP — без UDP заезд не поедет.</summary>
    UdpOnly,
}

/// <summary>Результат входа: либо сессия, либо текст ошибки для показа игроку.</summary>
public sealed record AuthResult(AuthSuccessMessage? Session, string? Error, ErrorCode? Code = null);

/// <summary>
/// Соединение клиента с сервером: подключение и Hello, ответы на Ping, вход по логину и паролю.
/// Остальные сообщения от сервера уходят в <see cref="MessageReceived"/> в потоке интерфейса.
/// </summary>
public sealed class ServerConnection : IDisposable
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(10);

    private readonly string _host;
    private readonly int _port;
    private PacketConnection? _connection;
    private CancellationTokenSource? _lifetime;
    private TaskCompletionSource<IMessage>? _pendingAuth;
    private UdpLink? _udp;

    public ServerConnection(string host, int port)
    {
        _host = host;
        _port = port;
    }

    /// <summary>Файл с адресом сервера рядом с программой — его правят тестеры в готовой сборке.</summary>
    public const string AddressFileName = "server.txt";

    /// <summary>
    /// Адрес сервера (<c>host:port</c>, порт можно не писать). Откуда берётся, по порядку: аргумент
    /// <c>--server=host:port</c>, переменная RF_SERVER, первая непустая строка файла <see cref="AddressFileName"/>
    /// рядом с программой (строки с <c>#</c> — комментарии), иначе локальный сервер.
    /// </summary>
    public static ServerConnection FromEnvironment()
    {
        var value = Environment.GetCommandLineArgs().Skip(1)
            .FirstOrDefault(arg => arg.StartsWith("--server=", StringComparison.Ordinal))?["--server=".Length..];
        if (string.IsNullOrWhiteSpace(value))
            value = Environment.GetEnvironmentVariable("RF_SERVER");
        if (string.IsNullOrWhiteSpace(value))
            value = ReadAddressFile();

        if (!string.IsNullOrWhiteSpace(value))
        {
            var parts = value.Trim().Split(':', 2);
            return new ServerConnection(parts[0], parts.Length == 2 && int.TryParse(parts[1], out var port) ? port : ProtocolConstants.DefaultPort);
        }

        return new ServerConnection("127.0.0.1", ProtocolConstants.DefaultPort);
    }

    private static string? ReadAddressFile()
    {
        var path = Path.Combine(AppContext.BaseDirectory, AddressFileName);
        try
        {
            return File.Exists(path)
                ? File.ReadLines(path).Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0 && !line.StartsWith('#'))
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Режим сети из аргументов запуска: <c>--tcp</c>, <c>--udp</c> или смешанный по умолчанию.</summary>
    public NetworkMode Mode { get; } = ReadNetworkMode();

    private static NetworkMode ReadNetworkMode()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (args.Contains("--tcp") || Environment.GetEnvironmentVariable("RF_NO_UDP") == "1")
            return NetworkMode.TcpOnly;
        return args.Contains("--udp") ? NetworkMode.UdpOnly : NetworkMode.Mixed;
    }

    /// <summary>Надпись для игрового поля: каким протоколом сейчас идут ввод и снапшоты.</summary>
    public string NetworkLabel => (Mode, UsesUdp) switch
    {
        (NetworkMode.TcpOnly, _) => "Сеть: только TCP",
        (NetworkMode.UdpOnly, true) => "Сеть: только UDP",
        (NetworkMode.UdpOnly, false) => "Сеть: UDP нет связи",
        (_, true) => "Сеть: TCP + UDP",
        _ => "Сеть: TCP (UDP не прошёл)",
    };

    public bool IsConnected => _connection is { IsClosed: false };

    /// <summary>Вошедший пользователь, пока соединение живо.</summary>
    public AuthSuccessMessage? Session { get; private set; }

    public string Token => Session?.Token ?? string.Empty;

    /// <summary>Ввод и снапшоты заезда сейчас идут по UDP (иначе — по TCP).</summary>
    public bool UsesUdp => _udp?.IsActive == true;

    /// <summary>Сообщение от сервера (кроме служебных Ping и ответа на вход), в потоке интерфейса.</summary>
    public event Action<IMessage>? MessageReceived;

    /// <summary>Соединение потеряно или закрыто сервером (в потоке интерфейса).</summary>
    public event Action<string>? Disconnected;

    public Task<AuthResult> LoginAsync(string login, string password) =>
        AuthenticateAsync(new LoginMessage(login, password));

    /// <summary>
    /// Регистрирует игрока. Сервер при этом сразу выполняет вход, но экран регистрации должен вернуть игрока
    /// ко входу, поэтому после успеха соединение закрывается и сессии нет.
    /// </summary>
    public async Task<AuthResult> RegisterAsync(string login, string password)
    {
        var result = await AuthenticateAsync(new RegisterMessage(login, password));
        if (result.Session is not null)
            Close();
        return result;
    }

    /// <summary>Текст для игрока, когда сообщение не ушло.</summary>
    public const string NoConnectionText = "Нет соединения с сервером.";

    /// <summary>
    /// Отправить, не дожидаясь (для обработчиков интерфейса). Если соединения нет или оно оборвалось,
    /// <paramref name="onFailure"/> получает текст для игрока; закрытие соединения само придёт через <see cref="Disconnected"/>.
    /// </summary>
    public async void Post(IMessage message, Action<string>? onFailure = null)
    {
        try
        {
            await SendAsync(message);
        }
        catch (Exception ex) when (IsSendFailure(ex))
        {
            onFailure?.Invoke(NoConnectionText);
        }
    }

    /// <summary>
    /// Частые сообщения заезда (ввод): по UDP, если он работает, иначе по TCP. Потерю связи покажет <see cref="Disconnected"/>.
    /// В режиме <c>--udp</c> запасного TCP нет: без UDP ввод не уходит — так видно, что заезд держится только на UDP.
    /// </summary>
    public void PostRealtime(IMessage message)
    {
        if (_udp is { IsActive: true } udp && IsConnected)
            udp.Send(message);
        else if (Mode != NetworkMode.UdpOnly)
            Post(message);
    }

    public void Dispose() => Close();

    private ValueTask SendAsync(IMessage message) =>
        _connection is { IsClosed: false } connection
            ? connection.SendAsync(message)
            : throw new InvalidOperationException(NoConnectionText);

    private static bool IsSendFailure(Exception ex) =>
        ex is SocketException or IOException or ObjectDisposedException or InvalidOperationException;

    private async Task<AuthResult> AuthenticateAsync(IMessage request)
    {
        try
        {
            if (!IsConnected && await ConnectAsync() is { } connectError)
                return new AuthResult(null, connectError);

            var pending = new TaskCompletionSource<IMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingAuth = pending;
            await SendAsync(request);

            var reply = await pending.Task.WaitAsync(ReplyTimeout);
            switch (reply)
            {
                case AuthSuccessMessage success:
                    Session = success;
                    await OpenUdpAsync(success.Token);
                    return new AuthResult(success, null);
                case ErrorMessage error:
                    if (error.Code == ErrorCode.TooManyAttempts)
                        Close(); // сервер сейчас разорвёт соединение — следующая попытка подключится заново
                    return new AuthResult(null, error.Message, error.Code);
                default:
                    return new AuthResult(null, "Неожиданный ответ сервера.");
            }
        }
        catch (TimeoutException)
        {
            Close();
            return new AuthResult(null, "Сервер не отвечает. Попробуйте ещё раз.");
        }
        catch (Exception ex) when (IsSendFailure(ex))
        {
            Close();
            return new AuthResult(null, "Соединение с сервером потеряно. Попробуйте ещё раз.");
        }
        finally
        {
            _pendingAuth = null;
        }
    }

    /// <returns>Текст ошибки или <c>null</c>, если подключились и сервер принял Hello.</returns>
    private async Task<string?> ConnectAsync()
    {
        Close();

        using var timeout = new CancellationTokenSource(ConnectTimeout);
        PacketConnection connection;
        try
        {
            connection = await PacketConnection.ConnectAsync(_host, _port, timeout.Token);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return $"Не удалось подключиться к серверу ({_host}:{_port}).";
        }

        try
        {
            await connection.SendAsync(new HelloMessage(ProtocolConstants.Version), timeout.Token);
            var packet = await connection.ReceiveAsync(timeout.Token);
            if (packet is null)
            {
                connection.Dispose();
                return "Сервер закрыл соединение.";
            }

            switch (MessageSerializer.Deserialize(packet.Value))
            {
                case WelcomeMessage:
                    break;
                case ErrorMessage error:
                    connection.Dispose();
                    return error.Code == ErrorCode.UnsupportedVersion
                        ? $"{error.Message} Запустите клиент и сервер из одной версии проекта."
                        : error.Message;
                default:
                    connection.Dispose();
                    return "Неожиданный ответ сервера.";
            }
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ProtocolException or IOException)
        {
            connection.Dispose();
            return "Не удалось связаться с сервером.";
        }

        _connection = connection;
        _lifetime = new CancellationTokenSource();
        _ = Task.Run(() => ReceiveLoopAsync(connection, _lifetime.Token));
        return null;
    }

    private async Task ReceiveLoopAsync(PacketConnection connection, CancellationToken token)
    {
        var reason = "сервер закрыл соединение";
        try
        {
            while (await connection.ReceiveAsync(token) is { } packet)
            {
                var received = MessageSerializer.Deserialize(packet);
                switch (received)
                {
                    case PingMessage ping:
                        await connection.SendAsync(new PongMessage(ping.Timestamp), token);
                        break;
                    case DisconnectMessage disconnect:
                        reason = disconnect.Reason;
                        return;
                    case AuthSuccessMessage or ErrorMessage when _pendingAuth is { } pending:
                        pending.TrySetResult(received);
                        break;
                    case RaceSnapshotMessage when Mode == NetworkMode.UdpOnly:
                        break; // --udp: снапшоты принимаем только по UDP, запасной TCP-путь сервера не используем
                    case var message:
                        Dispatcher.UIThread.Post(() => MessageReceived?.Invoke(message));
                        break;
                }
            }
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return; // Закрыли сами.
        }
        catch (Exception ex) when (ex is SocketException or IOException or ProtocolException or ObjectDisposedException)
        {
            reason = "сетевая ошибка";
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _pendingAuth?.TrySetException(new IOException(reason));

                // Сразу помечаем соединение закрытым, чтобы следующий вход переподключился.
                // Сообщение «соединение потеряно» нужно только вошедшему игроку; при неудачном входе
                // (например, сервер закрыл соединение после слишком многих попыток) важнее текст ошибки входа.
                var wasLoggedIn = Session is not null;
                if (ReferenceEquals(_connection, connection))
                    Close();
                if (wasLoggedIn)
                    Dispatcher.UIThread.Post(() => Disconnected?.Invoke(reason));
            }
        }
    }

    /// <summary>UDP — дополнение к TCP: не открылся (или запуск с <c>--tcp</c>) — игра просто идёт по TCP.</summary>
    private async Task OpenUdpAsync(string token)
    {
        _udp?.Dispose();
        _udp = null;
        if (Mode == NetworkMode.TcpOnly)
            return;

        var lifetime = _lifetime;
        _udp = await UdpLink.OpenAsync(_host, _port, token, message =>
        {
            if (message is RaceSnapshotMessage)
                Dispatcher.UIThread.Post(() =>
                {
                    if (ReferenceEquals(lifetime, _lifetime))
                        MessageReceived?.Invoke(message);
                });
        });
    }

    private void Close()
    {
        Session = null;
        _udp?.Dispose();
        _udp = null;
        _lifetime?.Cancel();
        _lifetime?.Dispose();
        _lifetime = null;
        _connection?.Dispose();
        _connection = null;
    }
}
