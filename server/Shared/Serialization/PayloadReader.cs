using System.Buffers.Binary;
using System.Text;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Serialization;

/// <summary>
/// Чтение полей payload в формате <see cref="PayloadWriter"/>.
/// При нехватке данных бросает <see cref="ProtocolException"/>, а не IndexOutOfRange:
/// данные пришли из сети и считаются недоверенными.
/// </summary>
public ref struct PayloadReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly ReadOnlySpan<byte> _data;
    private int _position;

    public PayloadReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _position = 0;
    }

    public readonly int Remaining => _data.Length - _position;

    public byte ReadByte() => Take(1)[0];

    public bool ReadBool() => ReadByte() switch
    {
        0 => false,
        1 => true,
        var b => throw new ProtocolException($"Некорректное значение bool: {b}."),
    };

    public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16BigEndian(Take(sizeof(ushort)));

    public int ReadInt32() => BinaryPrimitives.ReadInt32BigEndian(Take(sizeof(int)));

    public long ReadInt64() => BinaryPrimitives.ReadInt64BigEndian(Take(sizeof(long)));

    public float ReadSingle() => BinaryPrimitives.ReadSingleBigEndian(Take(sizeof(float)));

    public string ReadString()
    {
        var length = ReadUInt16();
        var bytes = Take(length);
        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException ex)
        {
            throw new ProtocolException("Строка содержит некорректный UTF-8.", ex);
        }
    }

    public ReadOnlySpan<byte> ReadBytes(int count) => Take(count);

    /// <summary>Читает список в формате <see cref="PayloadWriter.WriteList{T}"/>.</summary>
    public T[] ReadList<T>(ItemReader<T> readItem)
    {
        var count = ReadUInt16();

        // Каждый элемент занимает хотя бы 1 байт — защита от огромного count в мусорном пакете.
        if (count > Remaining)
        {
            throw new ProtocolException($"Список объявляет {count} элементов, а данных осталось {Remaining} B.");
        }

        var items = new T[count];
        for (var i = 0; i < count; i++)
        {
            items[i] = readItem(ref this);
        }

        return items;
    }

    /// <summary>Проверяет, что payload прочитан полностью — лишние байты считаются ошибкой протокола.</summary>
    public readonly void EnsureEnd()
    {
        if (Remaining != 0)
        {
            throw new ProtocolException($"В payload остались лишние байты: {Remaining}.");
        }
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > Remaining)
        {
            throw new ProtocolException(
                $"Payload усечён: нужно {count} B, осталось {Remaining} B.");
        }

        var slice = _data.Slice(_position, count);
        _position += count;
        return slice;
    }
}

/// <summary>Чтение одного элемента списка (ref struct нельзя передать в обычный Func).</summary>
public delegate T ItemReader<out T>(ref PayloadReader reader);
