using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using RoadFighter.Server.Handlers;
using RoadFighter.Server.Networking;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Sessions;

/// <summary>
/// Сессия одного клиента. Внутри работают три независимые задачи:
/// <list type="bullet">
///   <item>receive — читает пакеты из сокета и передаёт их обработчику;</item>
///   <item>send — единственный писатель в сокет, берёт пакеты из очереди;</item>
///   <item>heartbeat — шлёт Ping и отключает молчащих клиентов.</item>
/// </list>
/// Любая ошибка (сеть, протокол, баг обработчика) завершает только эту сессию.
/// Сессия заканчивается, когда исходящая очередь закрыта и досылана (см. <see cref="Disconnect"/>).
/// </summary>
internal sealed class ClientSession : IDisposable
{
    private readonly PacketConnection _connection;
    private readonly IMessageHandler _handler;
    private readonly ServerOptions _options;
    private readonly ILogger _logger;
    private readonly Channel<Packet> _outgoing;
    private readonly CancellationTokenSource _cts = new();
    private readonly long _connectedAt = Environment.TickCount64;
    private long _lastReceivedAt;
    private long _lastRttMs = -1;
    private AuthenticatedUser? _user;
    private int _handshakeCompleted;
    private int _failedLoginAttempts;
    private string? _closeReason;
    private UdpGateway? _udp;
    private EndPoint? _udpEndPoint;
    private long _udpConfirmedAt;
    private readonly Lock _udpLock = new();

    public ClientSession(int id, PacketConnection connection, IMessageHandler handler, ServerOptions options, ILogger logger)
    {
        Id = id;
        _connection = connection;
        _handler = handler;
        _options = options;
        _logger = logger;
        _lastReceivedAt = _connectedAt;
        _outgoing = Channel.CreateBounded<Packet>(new BoundedChannelOptions(options.SendQueueCapacity)
        {
            SingleReader = true,
            SingleWriter = false,
        });
    }

    public int Id { get; }

    /// <summary>Фильтр длины и спама для чатов этого соединения.</summary>
    public ChatGuard Chat { get; } = new();

    public EndPoint? RemoteEndPoint => _connection.RemoteEndPoint;

    /// <summary>Выполнен ли Hello (согласование версии протокола).</summary>
    public bool IsHandshakeCompleted => Volatile.Read(ref _handshakeCompleted) != 0;

    /// <summary>Вошедший пользователь или <c>null</c>, если вход не выполнен.</summary>
    public AuthenticatedUser? User => Volatile.Read(ref _user);

    public bool IsClosing => CloseReason is not null;

    public string? CloseReason => Volatile.Read(ref _closeReason);

    /// <summary>Последний измеренный RTT в миллисекундах (-1 — ещё не измерен).</summary>
    public long LastRttMs => Interlocked.Read(ref _lastRttMs);

    /// <summary>Завершается, когда сессия полностью закрыта. Никогда не завершается с ошибкой.</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    public override string ToString() => User is { } user ? $"#{Id} '{user.Login}'" : $"#{Id}";

    public void Start(CancellationToken serverToken) =>
        Completion = Task.Run(() => RunAsync(serverToken), CancellationToken.None);

    /// <summary>Отмечает успешный Hello. Возвращает false, если handshake уже был.</summary>
    public bool CompleteHandshake() => Interlocked.Exchange(ref _handshakeCompleted, 1) == 0;

    public void SignIn(AuthenticatedUser user)
    {
        ResetUdp();
        Volatile.Write(ref _user, user);
        Interlocked.Exchange(ref _failedLoginAttempts, 0);
    }

    /// <summary>Сбрасывает вход и возвращает пользователя, который был залогинен.</summary>
    public AuthenticatedUser? SignOut()
    {
        ResetUdp();
        return Interlocked.Exchange(ref _user, null);
    }

    /// <summary>
    /// Клиент прислал UdpHello с верным токеном: дальше ввод может приходить с этого адреса. Снапшоты пойдут по UDP,
    /// когда клиент подтвердит, что получает датаграммы сервера (<paramref name="confirmed"/>).
    /// </summary>
    /// <returns><c>true</c>, если UDP только что заработал в обе стороны (для журнала).</returns>
    public bool BindUdp(UdpGateway gateway, EndPoint endPoint, bool confirmed)
    {
        lock (_udpLock)
        {
            if (!endPoint.Equals(_udpEndPoint))
                _udpConfirmedAt = 0;
            var wasConfirmed = _udpConfirmedAt != 0;
            _udp = gateway;
            _udpEndPoint = endPoint;
            if (confirmed)
                _udpConfirmedAt = Environment.TickCount64;
            return confirmed && !wasConfirmed;
        }
    }

    /// <summary>Пришла датаграмма от привязанного адреса — UDP жив.</summary>
    public void OnUdpReceived(EndPoint endPoint, bool confirmed)
    {
        lock (_udpLock)
        {
            if (confirmed && endPoint.Equals(_udpEndPoint))
                _udpConfirmedAt = Environment.TickCount64;
        }
    }

    /// <summary>Снапшоты идут по UDP: адрес привязан и подтверждён недавно (иначе — по TCP).</summary>
    public bool UsesUdp
    {
        get
        {
            lock (_udpLock)
                return _udp is not null && _udpConfirmedAt != 0
                    && Environment.TickCount64 - _udpConfirmedAt < _options.UdpTimeout.TotalMilliseconds;
        }
    }

    /// <summary>Частые сообщения заезда (снапшоты): по UDP, если он работает, иначе обычной очередью TCP.</summary>
    public void SendRealtime(Packet packet)
    {
        UdpGateway? udp;
        EndPoint? endPoint;
        lock (_udpLock)
        {
            udp = _udp;
            endPoint = _udpEndPoint;
        }

        if (udp is not null && endPoint is not null && UsesUdp && Datagram.Fits(packet) && !IsClosing)
            udp.Send(endPoint, packet);
        else
            Send(packet);
    }

    private void ResetUdp()
    {
        lock (_udpLock)
        {
            _udp = null;
            _udpEndPoint = null;
            _udpConfirmedAt = 0;
        }
    }

    /// <summary>
    /// Обновляет скин и улучшения вошедшего пользователя (после покупки или загрузки профиля). Если за это время
    /// через соединение вошёл другой пользователь, ничего не меняет.
    /// </summary>
    public void UpdateLoadout(long userId, byte skinNumber, UpgradeLevels upgrades)
    {
        while (Volatile.Read(ref _user) is { } current && current.UserId == userId)
        {
            var updated = current with { SkinNumber = skinNumber, Upgrades = upgrades };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _user, updated, current), current))
                return;
        }
    }

    /// <summary>Учитывает неудачную попытку входа и возвращает их количество.</summary>
    public int RegisterFailedLogin() => Interlocked.Increment(ref _failedLoginAttempts);

    public void OnPong(PongMessage pong) =>
        Interlocked.Exchange(ref _lastRttMs, Environment.TickCount64 - pong.Timestamp);

    public void Send(IMessage message) => Send(MessageSerializer.Serialize(message));

    /// <summary>Ставит пакет в очередь отправки. Не блокирует вызывающего.</summary>
    public void Send(Packet packet)
    {
        if (_outgoing.Writer.TryWrite(packet) || IsClosing)
        {
            return;
        }

        _logger.LogWarning("Клиент {Session}: очередь отправки переполнена ({Capacity}), отключаем.", this, _options.SendQueueCapacity);
        Disconnect("переполнена очередь отправки");
    }

    /// <summary>
    /// Инициирует закрытие сессии: отправляет <paramref name="finalMessage"/> (если задан),
    /// досылает очередь и закрывает сокет. Повторные вызовы игнорируются.
    /// </summary>
    public void Disconnect(string reason, IMessage? finalMessage = null)
    {
        if (Interlocked.CompareExchange(ref _closeReason, reason, null) is not null)
        {
            return;
        }

        if (finalMessage is not null)
        {
            _outgoing.Writer.TryWrite(MessageSerializer.Serialize(finalMessage));
        }

        _outgoing.Writer.TryComplete();

        // Клиент может не читать данные — не ждём досылки бесконечно.
        try
        {
            _cts.CancelAfter(_options.DisconnectDrainTimeout);
        }
        catch (ObjectDisposedException)
        {
            // Сессия уже завершена.
        }
    }

    public void Dispose()
    {
        _connection.Dispose();
        _cts.Dispose();
    }

    private async Task RunAsync(CancellationToken serverToken)
    {
        var token = _cts.Token;
        using var registration = serverToken.Register(() =>
        {
            Interlocked.CompareExchange(ref _closeReason, "сервер остановлен", null);
            _cts.Cancel();
        });

        var receiveTask = ReceiveLoopAsync(token);
        var heartbeatTask = HeartbeatLoopAsync(token);

        // Отправка завершается последней: когда очередь закрыта и пуста, по ошибке или по отмене.
        await SendLoopAsync(token);

        await _cts.CancelAsync();
        _connection.Close();
        await Task.WhenAll(receiveTask, heartbeatTask);
    }

    private async Task ReceiveLoopAsync(CancellationToken token)
    {
        try
        {
            while (!IsClosing)
            {
                var packet = await _connection.ReceiveAsync(token);
                if (packet is null)
                {
                    Disconnect("клиент закрыл соединение");
                    return;
                }

                Volatile.Write(ref _lastReceivedAt, Environment.TickCount64);
                var message = MessageSerializer.Deserialize(packet.Value);
                // Логируем только тип: в сообщениях бывают пароли и токены.
                _logger.LogTrace("Клиент {Session} → {Type}", this, message.Type);
                await _handler.HandleAsync(this, message, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Штатная остановка.
        }
        catch (ProtocolException ex)
        {
            _logger.LogWarning("Клиент {Session}: нарушение протокола — {Error}", this, ex.Message);
            Disconnect($"нарушение протокола: {ex.Message.TrimEnd('.')}", new ErrorMessage(ErrorCode.ProtocolViolation, ex.Message));
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            Disconnect(DescribeConnectionError(ex));
        }
        catch (Exception ex)
        {
            // Баг в обработчике не должен ронять сервер — только эту сессию.
            _logger.LogError(ex, "Клиент {Session}: необработанное исключение в обработчике.", this);
            Disconnect("внутренняя ошибка сервера", new ErrorMessage(ErrorCode.Unknown, "Внутренняя ошибка сервера."));
        }
    }

    private async Task SendLoopAsync(CancellationToken token)
    {
        try
        {
            await foreach (var packet in _outgoing.Reader.ReadAllAsync(token))
            {
                await _connection.SendAsync(packet, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Остановка сервера или истёк таймаут досылки.
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            Disconnect(DescribeConnectionError(ex));
        }
    }

    private async Task HeartbeatLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(_options.HeartbeatInterval);
        try
        {
            while (!IsClosing && await timer.WaitForNextTickAsync(token))
            {
                var now = Environment.TickCount64;

                if (!IsHandshakeCompleted && now - _connectedAt > _options.HandshakeTimeout.TotalMilliseconds)
                {
                    Disconnect("не прислал Hello вовремя", new DisconnectMessage("Handshake timeout"));
                    return;
                }

                var silenceMs = now - Volatile.Read(ref _lastReceivedAt);
                if (silenceMs > _options.ClientTimeout.TotalMilliseconds)
                {
                    Disconnect($"таймаут heartbeat ({silenceMs} мс без данных)", new DisconnectMessage("Heartbeat timeout"));
                    return;
                }

                Send(new PingMessage(now));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Штатная остановка.
        }
    }

    private static bool IsConnectionError(Exception ex) =>
        ex is SocketException or ObjectDisposedException or IOException;

    private static string DescribeConnectionError(Exception ex) => ex switch
    {
        SocketException se => $"сетевая ошибка: {se.SocketErrorCode}",
        _ => "соединение закрыто",
    };
}
