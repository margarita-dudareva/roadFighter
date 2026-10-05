using System.Buffers.Binary;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Framing;

/// <summary>Упаковка пакета в кадр <c>[length][type][payload]</c> (big-endian).</summary>
public static class FrameEncoder
{
    public static byte[] Encode(Packet packet) => Encode(packet.Type, packet.Payload.Span);

    public static byte[] Encode(PacketType type, ReadOnlySpan<byte> payload)
    {
        var frame = new byte[ProtocolConstants.HeaderSize + payload.Length];
        WriteHeader(frame, type, payload.Length);
        payload.CopyTo(frame.AsSpan(ProtocolConstants.HeaderSize));
        return frame;
    }

    public static void WriteHeader(Span<byte> destination, PacketType type, int payloadLength)
    {
        if (payloadLength is < 0 or > ProtocolConstants.MaxPayloadSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(payloadLength),
                payloadLength,
                $"Размер payload должен быть в диапазоне 0..{ProtocolConstants.MaxPayloadSize}.");
        }

        BinaryPrimitives.WriteUInt32BigEndian(destination, (uint)payloadLength);
        BinaryPrimitives.WriteUInt16BigEndian(destination[ProtocolConstants.LengthFieldSize..], (ushort)type);
    }
}
