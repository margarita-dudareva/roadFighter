using System.Buffers.Binary;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Framing;

/// <summary>
/// Потоковый разборщик кадров. TCP — это поток байт без границ сообщений: один вызов
/// Receive может вернуть половину кадра или несколько кадров сразу. Декодер накапливает
/// байты во внутреннем буфере и отдаёт пакеты только целиком.
/// </summary>
/// <remarks>
/// Типичное использование:
/// <code>
/// int n = await socket.ReceiveAsync(decoder.GetWriteBuffer(), ...);
/// decoder.Advance(n);
/// while (decoder.TryReadPacket(out var packet)) { ... }
/// </code>
/// Экземпляр не потокобезопасен — у каждого соединения свой декодер и один читатель.
/// </remarks>
public sealed class FrameDecoder
{
    private const int InitialCapacity = 4 * 1024;
    private const int MinReadSize = 1024;

    private readonly int _maxPayloadSize;
    private byte[] _buffer;
    private int _start; // начало ещё не разобранных данных
    private int _end;   // конец записанных данных

    public FrameDecoder(int maxPayloadSize = ProtocolConstants.MaxPayloadSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxPayloadSize);
        _maxPayloadSize = maxPayloadSize;
        _buffer = new byte[InitialCapacity];
    }

    /// <summary>Сколько байт получено, но ещё не собрано в пакет.</summary>
    public int BufferedBytes => _end - _start;

    /// <summary>Свободная часть буфера, в которую можно читать данные из сокета.</summary>
    public Memory<byte> GetWriteBuffer()
    {
        EnsureFreeSpace(MinReadSize);
        return _buffer.AsMemory(_end);
    }

    /// <summary>Сообщает декодеру, что в буфер из <see cref="GetWriteBuffer"/> записано <paramref name="count"/> байт.</summary>
    public void Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _buffer.Length - _end);
        _end += count;
    }

    /// <summary>Копирует данные в буфер декодера (удобно для тестов и не-сокетных источников).</summary>
    public void Append(ReadOnlySpan<byte> data)
    {
        EnsureFreeSpace(data.Length);
        data.CopyTo(_buffer.AsSpan(_end));
        _end += data.Length;
    }

    /// <summary>Пытается извлечь очередной полный пакет.</summary>
    /// <exception cref="ProtocolException">Заголовок объявляет payload больше допустимого.</exception>
    public bool TryReadPacket(out Packet packet)
    {
        packet = default;
        var available = _buffer.AsSpan(_start, BufferedBytes);
        if (available.Length < ProtocolConstants.HeaderSize)
        {
            return false;
        }

        var payloadLength = BinaryPrimitives.ReadUInt32BigEndian(available);
        if (payloadLength > (uint)_maxPayloadSize)
        {
            throw new ProtocolException(
                $"Размер payload {payloadLength} B превышает лимит {_maxPayloadSize} B.");
        }

        var frameSize = ProtocolConstants.HeaderSize + (int)payloadLength;
        if (available.Length < frameSize)
        {
            return false;
        }

        var type = (PacketType)BinaryPrimitives.ReadUInt16BigEndian(available[ProtocolConstants.LengthFieldSize..]);

        // Копируем payload: буфер декодера будет переиспользован под следующие данные.
        byte[] payload = available.Slice(ProtocolConstants.HeaderSize, (int)payloadLength).ToArray();

        _start += frameSize;
        if (_start == _end)
        {
            _start = _end = 0;
        }

        packet = new Packet(type, payload);
        return true;
    }

    private void EnsureFreeSpace(int required)
    {
        if (_start == _end)
        {
            _start = _end = 0;
        }

        if (_buffer.Length - _end >= required)
        {
            return;
        }

        var buffered = BufferedBytes;
        if (_buffer.Length - buffered >= required)
        {
            // Места хватает, если сдвинуть неразобранный хвост в начало.
            Buffer.BlockCopy(_buffer, _start, _buffer, 0, buffered);
        }
        else
        {
            var newBuffer = new byte[Math.Max(_buffer.Length * 2, buffered + required)];
            Buffer.BlockCopy(_buffer, _start, newBuffer, 0, buffered);
            _buffer = newBuffer;
        }

        _start = 0;
        _end = buffered;
    }
}
