using System.Buffers.Binary;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Networking;

/// <summary>
/// Пакет протокола в одной UDP-датаграмме: <c>[тип 2 байта, big-endian][payload]</c>. Поле длины не нужно —
/// датаграмма приходит целиком или не приходит вовсе. По UDP идут только ввод и снапшоты, всё остальное — по TCP.
/// </summary>
public static class Datagram
{
    /// <summary>Пакеты больше этого размера по UDP не отправляются (идут по TCP): крупная датаграмма чаще теряется.</summary>
    public const int MaxSize = 8 * 1024;

    public static bool Fits(Packet packet) => ProtocolConstants.TypeFieldSize + packet.Payload.Length <= MaxSize;

    public static byte[] Encode(Packet packet)
    {
        var bytes = new byte[ProtocolConstants.TypeFieldSize + packet.Payload.Length];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)packet.Type);
        packet.Payload.Span.CopyTo(bytes.AsSpan(ProtocolConstants.TypeFieldSize));
        return bytes;
    }

    /// <summary>Разбирает датаграмму. <c>false</c> — она короче заголовка или больше лимита (такие просто отбрасываются).</summary>
    public static bool TryDecode(ReadOnlyMemory<byte> data, out Packet packet)
    {
        packet = default;
        if (data.Length < ProtocolConstants.TypeFieldSize || data.Length > MaxSize)
            return false;

        var type = (PacketType)BinaryPrimitives.ReadUInt16BigEndian(data.Span);
        packet = new Packet(type, data[ProtocolConstants.TypeFieldSize..].ToArray());
        return true;
    }
}
