using RoadFighter.Shared.Framing;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Tests;

public class FramingTests
{
    [Fact]
    public void Encode_WritesBigEndianHeader()
    {
        var frame = FrameEncoder.Encode(PacketType.Echo, [0xAA, 0xBB, 0xCC]);

        Assert.Equal(new byte[] { 0, 0, 0, 3, 0x00, 0x20, 0xAA, 0xBB, 0xCC }, frame);
    }

    [Fact]
    public void Encode_RejectsOversizedPayload()
    {
        var payload = new byte[ProtocolConstants.MaxPayloadSize + 1];

        Assert.Throws<ArgumentOutOfRangeException>(() => FrameEncoder.Encode(PacketType.Echo, payload));
    }

    [Fact]
    public void Decoder_ReadsSinglePacket()
    {
        var decoder = new FrameDecoder();
        decoder.Append(FrameEncoder.Encode(PacketType.Chat, [1, 2, 3]));

        Assert.True(decoder.TryReadPacket(out var packet));
        Assert.Equal(PacketType.Chat, packet.Type);
        Assert.Equal(new byte[] { 1, 2, 3 }, packet.Payload.ToArray());
        Assert.False(decoder.TryReadPacket(out _));
        Assert.Equal(0, decoder.BufferedBytes);
    }

    [Fact]
    public void Decoder_ReadsEmptyPayload()
    {
        var decoder = new FrameDecoder();
        decoder.Append(FrameEncoder.Encode(PacketType.Ping, []));

        Assert.True(decoder.TryReadPacket(out var packet));
        Assert.Equal(PacketType.Ping, packet.Type);
        Assert.True(packet.Payload.IsEmpty);
    }

    [Fact]
    public void Decoder_SplitsCoalescedPackets()
    {
        // Несколько кадров пришли одним куском — «склейка».
        var decoder = new FrameDecoder();
        decoder.Append([.. Frame(1, 10), .. Frame(2, 0), .. Frame(3, 300)]);

        var packets = DrainAll(decoder);

        Assert.Equal(3, packets.Count);
        Assert.Equal([10, 0, 300], packets.Select(p => p.Payload.Length));
        Assert.Equal([(PacketType)1, (PacketType)2, (PacketType)3], packets.Select(p => p.Type));
    }

    [Fact]
    public void Decoder_AssemblesPacketDeliveredByteByByte()
    {
        // Кадр пришёл по одному байту — «разрыв».
        var frame = Frame(7, 50);
        var decoder = new FrameDecoder();

        for (var i = 0; i < frame.Length - 1; i++)
        {
            decoder.Append(frame.AsSpan(i, 1));
            Assert.False(decoder.TryReadPacket(out _));
        }

        decoder.Append(frame.AsSpan(^1));
        Assert.True(decoder.TryReadPacket(out var packet));
        Assert.Equal(frame[ProtocolConstants.HeaderSize..], packet.Payload.ToArray());
    }

    [Fact]
    public void Decoder_HandlesEverySplitPointAcrossTwoPackets()
    {
        byte[] stream = [.. Frame(1, 5), .. Frame(2, 9)];

        for (var split = 0; split <= stream.Length; split++)
        {
            var decoder = new FrameDecoder();
            decoder.Append(stream.AsSpan(0, split));
            var packets = DrainAll(decoder);
            decoder.Append(stream.AsSpan(split));
            packets.AddRange(DrainAll(decoder));

            Assert.Equal(2, packets.Count);
            Assert.Equal(5, packets[0].Payload.Length);
            Assert.Equal(9, packets[1].Payload.Length);
        }
    }

    [Fact]
    public void Decoder_WorksThroughGetWriteBufferAndAdvance()
    {
        var decoder = new FrameDecoder();
        var frame = Frame(4, ProtocolConstants.MaxPayloadSize);
        var offset = 0;
        Packet packet;

        // Имитация чтения из сокета кусками произвольного размера.
        while (!decoder.TryReadPacket(out packet))
        {
            var buffer = decoder.GetWriteBuffer();
            var chunk = Math.Min(Math.Min(buffer.Length, 3000), frame.Length - offset);
            frame.AsSpan(offset, chunk).CopyTo(buffer.Span);
            decoder.Advance(chunk);
            offset += chunk;
        }

        Assert.Equal(frame.Length, offset);
        Assert.Equal(ProtocolConstants.MaxPayloadSize, packet.Payload.Length);
        Assert.Equal(frame[ProtocolConstants.HeaderSize..], packet.Payload.ToArray());
    }

    [Fact]
    public void Decoder_RejectsLengthAboveLimit()
    {
        var decoder = new FrameDecoder();
        decoder.Append([0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x20]);

        Assert.Throws<ProtocolException>(() => decoder.TryReadPacket(out _));
    }

    private static byte[] Frame(ushort type, int payloadLength)
    {
        var payload = Enumerable.Range(0, payloadLength).Select(i => (byte)i).ToArray();
        return FrameEncoder.Encode((PacketType)type, payload);
    }

    private static List<Packet> DrainAll(FrameDecoder decoder)
    {
        var packets = new List<Packet>();
        while (decoder.TryReadPacket(out var packet))
        {
            packets.Add(packet);
        }

        return packets;
    }
}
