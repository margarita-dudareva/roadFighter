using System.Net.Sockets;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;

namespace RoadFighter.Server.Tests.Infrastructure;

/// <summary>UDP-канал тестового клиента на «голом» <see cref="Socket"/>: датаграммы на порт сервера и обратно.</summary>
internal sealed class UdpTestChannel : IDisposable
{
    private readonly Socket _udp = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly byte[] _buffer = new byte[Datagram.MaxSize + 1];

    public UdpTestChannel(TestServer server) => _udp.Connect(server.LocalEndPoint);

    public async Task SendAsync(IMessage message) =>
        await _udp.SendAsync(Datagram.Encode(MessageSerializer.Serialize(message)), SocketFlags.None);

    /// <summary>Ждёт датаграмму нужного типа; <c>null</c>, если за <paramref name="timeout"/> такой не пришло.</summary>
    public async Task<T?> TryReceiveAsync<T>(TimeSpan timeout, Func<T, bool>? predicate = null)
        where T : class, IMessage
    {
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            while (true)
            {
                var length = await _udp.ReceiveAsync(_buffer, SocketFlags.None, cts.Token);
                if (Datagram.TryDecode(_buffer.AsMemory(0, length), out var packet)
                    && MessageSerializer.Deserialize(packet) is T typed
                    && (predicate is null || predicate(typed)))
                    return typed;
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Привязка как у настоящего клиента: Hello до первого Welcome, затем Hello с подтверждением.</summary>
    public async Task BindAsync(string token)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            await SendAsync(new UdpHelloMessage(token, Confirmed: false));
            if (await TryReceiveAsync<UdpWelcomeMessage>(TimeSpan.FromMilliseconds(300)) is not null)
            {
                await SendAsync(new UdpHelloMessage(token, Confirmed: true));
                return;
            }
        }

        Assert.Fail("Сервер не ответил на UdpHello.");
    }

    public void Dispose() => _udp.Dispose();
}
