using System.Net;
using System.Net.Sockets;
using RoadFighter.Shared.Framing;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Networking;

/// <summary>
/// Пакетное соединение поверх «голого» TCP <see cref="Socket"/>.
/// Чтение — из одного потока/задачи за раз; отправка потокобезопасна
/// (кадры разных отправителей не перемешиваются).
/// </summary>
public sealed class PacketConnection : IDisposable
{
    private readonly Socket _socket;
    private readonly FrameDecoder _decoder = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private int _closed;

    public PacketConnection(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);
        _socket = socket;
        // Игровой трафик — много мелких пакетов, алгоритм Нейгла добавляет задержку.
        _socket.NoDelay = true;
        RemoteEndPoint = socket.RemoteEndPoint;
    }

    public EndPoint? RemoteEndPoint { get; }

    public bool IsClosed => Volatile.Read(ref _closed) != 0;

    public static async Task<PacketConnection> ConnectAsync(string host, int port, CancellationToken cancellationToken = default)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(host, port, cancellationToken);
            return new PacketConnection(socket);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Читает следующий полный пакет.</summary>
    /// <returns>Пакет или <c>null</c>, если удалённая сторона штатно закрыла соединение.</returns>
    /// <exception cref="ProtocolException">Битый кадр или обрыв посреди кадра.</exception>
    /// <exception cref="SocketException">Сетевая ошибка (например, connection reset).</exception>
    public async ValueTask<Packet?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            if (_decoder.TryReadPacket(out var packet))
            {
                return packet;
            }

            var received = await _socket.ReceiveAsync(_decoder.GetWriteBuffer(), SocketFlags.None, cancellationToken);
            if (received == 0)
            {
                if (_decoder.BufferedBytes > 0)
                {
                    throw new ProtocolException(
                        $"Соединение закрыто посреди кадра ({_decoder.BufferedBytes} B не разобрано).");
                }

                return null;
            }

            _decoder.Advance(received);
        }
    }

    public ValueTask SendAsync(IMessage message, CancellationToken cancellationToken = default) =>
        SendAsync(MessageSerializer.Serialize(message), cancellationToken);

    public ValueTask SendAsync(Packet packet, CancellationToken cancellationToken = default) =>
        SendRawAsync(FrameEncoder.Encode(packet), cancellationToken);

    /// <summary>
    /// Отправляет байты как есть, без фрейминга. Нужен для отладки (склейка/разрыв кадров,
    /// мусорные данные) и для отправки заранее собранных кадров.
    /// </summary>
    public async ValueTask SendRawAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            // Send может отправить не всё — досылаем остаток.
            while (!data.IsEmpty)
            {
                var sent = await _socket.SendAsync(data, SocketFlags.None, cancellationToken);
                data = data[sent..];
            }
        }
        finally
        {
            _sendLock.Release();
        }
    }

    /// <summary>Штатное закрытие: досылает буфер и отправляет FIN.</summary>
    public void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        try
        {
            _socket.Shutdown(SocketShutdown.Both);
        }
        catch (SocketException)
        {
            // Соединение уже разорвано — закрываем как есть.
        }

        _socket.Dispose();
    }

    /// <summary>Аварийный обрыв (RST) — имитирует падение клиента или выдернутый кабель.</summary>
    public void Abort()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        _socket.LingerState = new LingerOption(enable: true, seconds: 0);
        _socket.Dispose();
    }

    public void Dispose() => Close();
}
