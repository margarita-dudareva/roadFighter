using System.Net;
using System.Net.Sockets;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;

namespace RoadFighter.Client.Network;

/// <summary>
/// UDP-канал к тому же порту сервера. Раз в секунду шлёт <see cref="UdpHelloMessage"/> (привязка по токену и
/// keep-alive для NAT) и принимает датаграммы сервера — снапшоты заезда. Канал считается рабочим, пока от сервера
/// что-то приходило за последние <see cref="ActiveTimeout"/>; иначе ввод идёт по TCP, а сервер сам вернёт снапшоты на TCP.
/// <para>Работает на «голом» <see cref="Socket"/> (<see cref="SocketType.Dgram"/>), без обёртки <c>UdpClient</c>.</para>
/// </summary>
internal sealed class UdpLink : IDisposable
{
    private static readonly TimeSpan HelloInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ActiveTimeout = TimeSpan.FromSeconds(3);

    private readonly Socket _udp;
    private readonly string _token;
    private readonly Action<IMessage> _onMessage;
    private readonly CancellationTokenSource _cts = new();
    private long _lastReceivedAt;

    private UdpLink(Socket udp, string token, Action<IMessage> onMessage)
    {
        _udp = udp;
        _token = token;
        _onMessage = onMessage;
        _ = Task.Run(() => HelloLoopAsync(_cts.Token));
        _ = Task.Run(() => ReceiveLoopAsync(_cts.Token));
    }

    /// <summary>Датаграммы от сервера приходят — ввод можно слать по UDP.</summary>
    public bool IsActive
    {
        get
        {
            var last = Interlocked.Read(ref _lastReceivedAt);
            return last != 0 && Environment.TickCount64 - last < ActiveTimeout.TotalMilliseconds;
        }
    }

    /// <summary>Открывает канал; <c>null</c>, если UDP недоступен (тогда вся игра идёт по TCP).</summary>
    public static async Task<UdpLink?> OpenAsync(string host, int port, string token, Action<IMessage> onMessage)
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host);
            var address = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault();
            if (address is null)
                return null;

            // Connect у UDP-сокета ничего не отправляет: только запоминает адрес сервера для Send/Receive
            // и отбрасывает датаграммы с чужих адресов.
            var udp = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                udp.Connect(address, port);
            }
            catch
            {
                udp.Dispose();
                throw;
            }

            return new UdpLink(udp, token, onMessage);
        }
        catch (SocketException)
        {
            return null;
        }
    }

    public async void Send(IMessage message)
    {
        try
        {
            await _udp.SendAsync(Datagram.Encode(MessageSerializer.Serialize(message)), SocketFlags.None, _cts.Token);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // датаграмма потерялась — следующий ввод повторит её содержимое
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _udp.Dispose();
        _cts.Dispose();
    }

    private async Task HelloLoopAsync(CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(HelloInterval);
            do
            {
                Send(new UdpHelloMessage(_token, Confirmed: IsActive));
            }
            while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken token)
    {
        // +1 байт: датаграмма больше лимита не уместится целиком, и TryDecode её отбросит
        var buffer = new byte[Datagram.MaxSize + 1];
        while (!token.IsCancellationRequested)
        {
            try
            {
                var length = await _udp.ReceiveAsync(buffer, SocketFlags.None, token);
                if (!Datagram.TryDecode(buffer.AsMemory(0, length), out var packet))
                    continue;

                var message = MessageSerializer.Deserialize(packet);
                var firstReply = Interlocked.Exchange(ref _lastReceivedAt, Environment.TickCount64) == 0;
                if (message is UdpWelcomeMessage)
                {
                    if (firstReply)
                        Send(new UdpHelloMessage(_token, Confirmed: true)); // не ждём секунду до следующего Hello
                    continue;
                }

                _onMessage(message);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception ex) when (ex is SocketException or RoadFighter.Shared.Protocol.ProtocolException)
            {
                // ICMP «порт недоступен» (сервер без UDP) или битая датаграмма — продолжаем слушать
            }
        }
    }
}
