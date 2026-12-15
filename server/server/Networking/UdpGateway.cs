using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using RoadFighter.Server.Handlers;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Networking;

/// <summary>
/// UDP на том же порту, что и TCP: принимает <see cref="UdpHelloMessage"/> (привязка адреса к сессии по токену)
/// и <see cref="PlayerInputMessage"/>, отправляет снапшоты заезда. Всё остальное — только по TCP.
/// Неизвестные, битые и чужие датаграммы молча отбрасываются: UDP-адрес легко подделать.
/// </summary>
internal sealed class UdpGateway(SessionManager sessions, LobbyHandler lobby, ILogger<UdpGateway> logger) : IAsyncDisposable
{
    // Windows: SIO_UDP_CONNRESET — не превращать ICMP «порт недоступен» от ушедшего клиента в ошибку приёма.
    private const int SioUdpConnReset = -1744830452;

    private readonly ConcurrentDictionary<EndPoint, ClientSession> _bound = new();
    private readonly CancellationTokenSource _cts = new();
    private Socket? _socket;
    private Task _receiveLoop = Task.CompletedTask;
    private int _disposed;

    public IPEndPoint? LocalEndPoint => (IPEndPoint?)_socket?.LocalEndPoint;

    public void Start(IPAddress address, int port)
    {
        var socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            if (address.Equals(IPAddress.IPv6Any))
                socket.DualMode = true;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                socket.IOControl(SioUdpConnReset, [0, 0, 0, 0], null);
            socket.Bind(new IPEndPoint(address, port));
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        _socket = socket;
        _receiveLoop = Task.Run(() => ReceiveLoopAsync(_cts.Token));
        logger.LogInformation("UDP слушает {EndPoint}.", LocalEndPoint);
    }

    /// <summary>Отправка датаграммы; потеря или ошибка не страшны — следующий снапшот придёт через тик.</summary>
    public void Send(EndPoint endPoint, Packet packet)
    {
        try
        {
            _socket?.SendTo(Datagram.Encode(packet), endPoint);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            logger.LogDebug("UDP → {EndPoint}: {Error}", endPoint, ex.Message);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        await _cts.CancelAsync();
        _socket?.Dispose();
        await _receiveLoop;
        _cts.Dispose();
    }

    private async Task ReceiveLoopAsync(CancellationToken token)
    {
        var buffer = new byte[Datagram.MaxSize + 1];
        EndPoint any = _socket!.AddressFamily == AddressFamily.InterNetworkV6
            ? new IPEndPoint(IPAddress.IPv6Any, 0)
            : new IPEndPoint(IPAddress.Any, 0);

        while (!token.IsCancellationRequested)
        {
            SocketReceiveFromResult result;
            try
            {
                result = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, any, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException ex)
            {
                // ConnectionReset и т. п. от одного клиента не должны останавливать приём от остальных
                logger.LogDebug("UDP: ошибка приёма {Error}", ex.SocketErrorCode);
                continue;
            }

            try
            {
                Handle(buffer.AsMemory(0, result.ReceivedBytes), result.RemoteEndPoint);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "UDP: ошибка обработки датаграммы от {EndPoint}.", result.RemoteEndPoint);
            }
        }
    }

    private void Handle(ReadOnlyMemory<byte> data, EndPoint from)
    {
        if (!Datagram.TryDecode(data, out var packet))
            return;

        IMessage message;
        try
        {
            message = MessageSerializer.Deserialize(packet);
        }
        catch (ProtocolException)
        {
            return;
        }

        switch (message)
        {
            case UdpHelloMessage hello:
                OnHello(hello, from);
                break;

            case PlayerInputMessage input
                when _bound.TryGetValue(from, out var session) && session.User is { } user && user.Token == input.Token:
                session.OnUdpReceived(from, confirmed: true);
                lobby.HandlePlayerInput(user, input);
                break;
        }
    }

    private void OnHello(UdpHelloMessage hello, EndPoint from)
    {
        var session = sessions.All.FirstOrDefault(s => !s.IsClosing && s.User?.Token == hello.Token);
        if (session is null)
            return;

        // старые привязки этой сессии (клиент сменил порт, например после переподключения Wi-Fi) больше не нужны
        foreach (var (endPoint, bound) in _bound)
            if (bound.IsClosing || (ReferenceEquals(bound, session) && !endPoint.Equals(from)))
                _bound.TryRemove(endPoint, out _);

        var copy = Copy(from);
        _bound[copy] = session;
        if (session.BindUdp(this, copy, hello.Confirmed))
            logger.LogInformation("Клиент {Session}: UDP работает ({EndPoint}) — ввод и снапшоты идут по UDP.", session, copy);
        Send(copy, MessageSerializer.Serialize(new UdpWelcomeMessage()));
    }

    // ReceiveFromAsync может переиспользовать объект адреса — храним копию
    private static EndPoint Copy(EndPoint endPoint) =>
        endPoint is IPEndPoint ip ? new IPEndPoint(ip.Address, ip.Port) : endPoint;
}
