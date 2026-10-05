using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Tests;

public class MessageSerializerTests
{
    private static readonly IMessage[] Samples =
    [
        new HelloMessage(ProtocolConstants.Version, "Игрок_1"),
        new WelcomeMessage(42, 5000),
        new DisconnectMessage("bye"),
        new ErrorMessage(ErrorCode.ServerFull, "Сервер заполнен"),
        new PingMessage(long.MaxValue),
        new PongMessage(-1),
        new EchoMessage(""),
        new ChatMessage("Привет, мир! 🚗"),
        new ChatBroadcastMessage(7, "Bob", "gg"),
    ];

    public static TheoryData<IMessage> AllMessages() => new(Samples);

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void RoundTrip_PreservesMessage(IMessage message)
    {
        var packet = MessageSerializer.Serialize(message);
        var restored = MessageSerializer.Deserialize(packet);

        Assert.Equal(message.Type, packet.Type);
        Assert.Equal(message, restored);
    }

    [Fact]
    public void EveryPacketType_IsCoveredByRoundTripTest()
    {
        // Защита от ситуации «добавили тип в enum, но забыли сериализатор/тест».
        var covered = Samples.Select(m => m.Type).ToHashSet();

        Assert.Equal(Enum.GetValues<PacketType>().ToHashSet(), covered);
    }

    [Fact]
    public void Deserialize_UnknownType_Throws()
    {
        var packet = new Packet((PacketType)0xBEEF, Array.Empty<byte>());

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void Deserialize_TruncatedPayload_Throws()
    {
        var packet = new Packet(PacketType.Ping, new byte[] { 0, 0, 0 });

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void Deserialize_TrailingBytes_Throws()
    {
        var valid = MessageSerializer.Serialize(new PingMessage(1));
        var packet = new Packet(PacketType.Ping, (byte[])[.. valid.Payload.Span, 0xFF]);

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void Deserialize_StringLengthBeyondPayload_Throws()
    {
        // Префикс длины строки = 100, а байт всего 2.
        var packet = new Packet(PacketType.Echo, new byte[] { 0, 100, 0x41, 0x42 });

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void Deserialize_InvalidUtf8_Throws()
    {
        var packet = new Packet(PacketType.Echo, new byte[] { 0, 2, 0xC3, 0x28 });

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }
}
