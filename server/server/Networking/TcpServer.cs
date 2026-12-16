using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoadFighter.Server.Handlers;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Networking;

/// <summary>
/// TCP-сервер на «голом» <see cref="Socket"/>: Bind → Listen → цикл Accept.
/// Каждый клиент обслуживается своей асинхронной <see cref="ClientSession"/>.
/// </summary>
internal sealed class TcpServer : IAsyncDisposable
{
    private readonly ServerOptions _options;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private readonly SessionManager _sessions;
    private readonly IMessageHandler _handler;
    private readonly UdpGateway _udp;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<ClientSession, Task> _sessionTasks = new();
    private Socket? _listener;
    private Task _acceptLoop = Task.CompletedTask;
    private int _state; // 0 — создан, 1 — запущен, 2 — остановлен

    public TcpServer(
        IOptions<ServerOptions> options,
        IMessageHandler handler,
        SessionManager sessions,
        UdpGateway udp,
        ILoggerFactory loggerFactory)
    {
        _udp = udp;
        _options = options.Value;
        _options.Validate();
        _handler = handler;
        _sessions = sessions;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<TcpServer>();
    }

    /// <summary>Фактический адрес прослушивания (полезно при <c>Port = 0</c>).</summary>
    public IPEndPoint LocalEndPoint =>
        (IPEndPoint?)_listener?.LocalEndPoint ?? throw new InvalidOperationException("Сервер не запущен.");

    public int ConnectedClients => _sessions.Count;

    public void Start()
    {
        if (Interlocked.CompareExchange(ref _state, 1, 0) != 0)
        {
            throw new InvalidOperationException("Сервер уже запускался.");
        }

        var bindAddress = _options.ParseBindAddress();
        var listener = new Socket(bindAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            if (bindAddress.Equals(IPAddress.IPv6Any))
            {
                // "::" + DualMode — принимаем и IPv4, и IPv6 подключения.
                listener.DualMode = true;
            }

            listener.Bind(new IPEndPoint(bindAddress, _options.Port));
            listener.Listen(_options.Backlog);
        }
        catch
        {
            listener.Dispose();
            throw;
        }

        _listener = listener;
        if (_options.UdpEnabled)
        {
            try
            {
                // UDP — на том же номере порта (при Port = 0 — на том, что выдала ОС для TCP)
                _udp.Start(bindAddress, LocalEndPoint.Port);
            }
            catch (SocketException ex)
            {
                _logger.LogWarning("UDP не запущен ({Error}) — игра пойдёт только по TCP.", ex.SocketErrorCode);
            }
        }

        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
        _logger.LogInformation("RoadFighter {AppVersion}: сервер слушает {EndPoint} (протокол v{Version}).",
            AppVersion, LocalEndPoint, ProtocolConstants.Version);
    }

    /// <summary>Версия сборки из Directory.Build.props, например «1.0.0».</summary>
    private static string AppVersion =>
        typeof(TcpServer).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";

    /// <summary>
    /// Корректная остановка: перестаём принимать подключения, рассылаем клиентам Disconnect
    /// и ждём закрытия сессий (не дольше <paramref name="timeout"/>).
    /// </summary>
    public async Task StopAsync(TimeSpan? timeout = null)
    {
        if (Interlocked.Exchange(ref _state, 2) != 1)
        {
            return;
        }

        _logger.LogInformation("Остановка сервера, клиентов онлайн: {Count}.", _sessions.Count);
        _listener?.Dispose();
        await _acceptLoop;

        // Accept-цикл остановлен — новых сессий не появится.
        var shutdown = new DisconnectMessage("Сервер остановлен");
        var sessions = _sessions.All.ToArray();
        foreach (var session in sessions)
        {
            session.Disconnect("сервер остановлен", shutdown);
        }

        // Ждём не только закрытия сокетов, но и уборки за пользователями (комнаты, статусы в БД).
        var allClosed = Task.WhenAll(_sessionTasks.Values);
        try
        {
            await allClosed.WaitAsync(timeout ?? _options.DisconnectDrainTimeout * 2);
        }
        catch (TimeoutException)
        {
            _logger.LogWarning("Не все сессии закрылись вовремя — прерываем принудительно.");
        }

        await _cts.CancelAsync();
        await allClosed;
        await _udp.DisposeAsync();
        _logger.LogInformation("Сервер остановлен.");
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _listener?.Dispose();
        _cts.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            Socket socket;
            try
            {
                socket = await _listener!.AcceptAsync(token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (ex is ObjectDisposedException || Volatile.Read(ref _state) == 2)
            {
                break; // listener закрыт в StopAsync
            }
            catch (SocketException ex)
            {
                // Например, клиент оборвал соединение до завершения Accept — сервер продолжает работу.
                _logger.LogWarning("Ошибка Accept: {Error}", ex.SocketErrorCode);
                continue;
            }

            OnClientAccepted(socket, token);
        }
    }

    private void OnClientAccepted(Socket socket, CancellationToken token)
    {
        var connection = new PacketConnection(socket);

        if (_sessions.Count >= _options.MaxClients)
        {
            _logger.LogWarning("Отказ {EndPoint}: достигнут лимит {Max} клиентов.", connection.RemoteEndPoint, _options.MaxClients);
            _ = RejectAsync(connection, new ErrorMessage(ErrorCode.ServerFull, "Сервер заполнен."));
            return;
        }

        var session = new ClientSession(
            _sessions.NextSessionId(),
            connection,
            _handler,
            _options,
            _loggerFactory.CreateLogger<ClientSession>());

        _sessions.Add(session);
        _logger.LogInformation(
            "Клиент {Session} подключился с {EndPoint}. Онлайн: {Count}.",
            session,
            session.RemoteEndPoint,
            _sessions.Count);

        session.Start(token);
        _sessionTasks[session] = CleanupWhenClosedAsync(session);
    }

    private async Task CleanupWhenClosedAsync(ClientSession session)
    {
        await session.Completion;
        var name = session.ToString();
        try
        {
            await _handler.OnSessionClosedAsync(session);
        }
        catch (Exception ex)
        {
            // Например, БД недоступна — сервер продолжает работу.
            _logger.LogError(ex, "Клиент {Session}: ошибка при уборке после отключения.", name);
        }

        _sessions.Remove(session);
        session.Dispose();
        _sessionTasks.TryRemove(session, out _);
        _logger.LogInformation(
            "Клиент {Session} отключён: {Reason}. Онлайн: {Count}.",
            name,
            session.CloseReason ?? "неизвестно",
            _sessions.Count);
    }

    private static async Task RejectAsync(PacketConnection connection, IMessage reason)
    {
        using (connection)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                await connection.SendAsync(reason, timeout.Token);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // Клиенту не удалось сообщить причину — просто закрываем.
            }
        }
    }
}
