using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>Преобразование типизированных сообщений в пакеты и обратно.</summary>
public static class MessageSerializer
{
    public static Packet Serialize(IMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var writer = new PayloadWriter();
        message.Write(writer);
        return new Packet(message.Type, writer.ToArray());
    }

    /// <exception cref="ProtocolException">Неизвестный тип пакета или некорректный payload.</exception>
    public static IMessage Deserialize(Packet packet)
    {
        var reader = new PayloadReader(packet.Payload.Span);
        IMessage message = packet.Type switch
        {
            PacketType.Hello => HelloMessage.Read(ref reader),
            PacketType.Welcome => WelcomeMessage.Read(ref reader),
            PacketType.Disconnect => DisconnectMessage.Read(ref reader),
            PacketType.Error => ErrorMessage.Read(ref reader),
            PacketType.Ping => PingMessage.Read(ref reader),
            PacketType.Pong => PongMessage.Read(ref reader),
            PacketType.Echo => EchoMessage.Read(ref reader),
            PacketType.Chat => ChatMessage.Read(ref reader),
            PacketType.ChatBroadcast => ChatBroadcastMessage.Read(ref reader),
            _ => throw new ProtocolException($"Неизвестный тип пакета 0x{(ushort)packet.Type:X4}."),
        };
        reader.EnsureEnd();
        return message;
    }
}
