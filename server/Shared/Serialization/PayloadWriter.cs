using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Serialization;

/// <summary>
/// Бинарная запись полей payload. Все числа — big-endian (сетевой порядок байт),
/// строки — <c>[uint16 длина в байтах][UTF-8]</c>.
/// </summary>
public sealed class PayloadWriter
{
    private readonly ArrayBufferWriter<byte> _buffer;

    public PayloadWriter(int initialCapacity = 64)
    {
        _buffer = new ArrayBufferWriter<byte>(initialCapacity);
    }

    public int Length => _buffer.WrittenCount;

    public ReadOnlySpan<byte> WrittenSpan => _buffer.WrittenSpan;

    public byte[] ToArray() => _buffer.WrittenSpan.ToArray();

    public void WriteByte(byte value)
    {
        _buffer.GetSpan(1)[0] = value;
        _buffer.Advance(1);
    }

    public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

    public void WriteUInt16(ushort value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(_buffer.GetSpan(sizeof(ushort)), value);
        _buffer.Advance(sizeof(ushort));
    }

    public void WriteInt32(int value)
    {
        BinaryPrimitives.WriteInt32BigEndian(_buffer.GetSpan(sizeof(int)), value);
        _buffer.Advance(sizeof(int));
    }

    public void WriteInt64(long value)
    {
        BinaryPrimitives.WriteInt64BigEndian(_buffer.GetSpan(sizeof(long)), value);
        _buffer.Advance(sizeof(long));
    }

    public void WriteSingle(float value)
    {
        BinaryPrimitives.WriteSingleBigEndian(_buffer.GetSpan(sizeof(float)), value);
        _buffer.Advance(sizeof(float));
    }

    public void WriteString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var byteCount = Encoding.UTF8.GetByteCount(value);
        if (byteCount > ProtocolConstants.MaxStringBytes)
        {
            throw new ArgumentException(
                $"Строка занимает {byteCount} B, максимум {ProtocolConstants.MaxStringBytes} B.", nameof(value));
        }

        WriteUInt16((ushort)byteCount);
        Encoding.UTF8.GetBytes(value, _buffer.GetSpan(byteCount));
        _buffer.Advance(byteCount);
    }

    public void WriteBytes(ReadOnlySpan<byte> value) => _buffer.Write(value);

    /// <summary>Список: <c>[uint16 количество][элементы]</c>.</summary>
    public void WriteList<T>(IReadOnlyCollection<T> items, Action<PayloadWriter, T> writeItem)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count > ushort.MaxValue)
        {
            throw new ArgumentException($"Слишком много элементов: {items.Count}.", nameof(items));
        }

        WriteUInt16((ushort)items.Count);
        foreach (var item in items)
        {
            writeItem(this, item);
        }
    }
}
