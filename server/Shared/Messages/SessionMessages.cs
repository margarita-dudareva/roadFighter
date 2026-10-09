using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C→S. Первое сообщение клиента после подключения: согласование версии протокола.</summary>
public sealed record HelloMessage(ushort ProtocolVersion) : IMessage
{
    public PacketType Type => PacketType.Hello;

    public void Write(PayloadWriter writer) => writer.WriteUInt16(ProtocolVersion);

    public static HelloMessage Read(ref PayloadReader reader) => new(reader.ReadUInt16());
}

/// <summary>S→C. Ответ на успешный <see cref="HelloMessage"/>.</summary>
public sealed record WelcomeMessage(int SessionId, int HeartbeatIntervalMs) : IMessage
{
    public PacketType Type => PacketType.Welcome;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(SessionId);
        writer.WriteInt32(HeartbeatIntervalMs);
    }

    public static WelcomeMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt32());
}

/// <summary>C↔S. Штатное закрытие соединения с указанием причины.</summary>
public sealed record DisconnectMessage(string Reason) : IMessage
{
    public PacketType Type => PacketType.Disconnect;

    public void Write(PayloadWriter writer) => writer.WriteString(Reason);

    public static DisconnectMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>S→C. Ошибка обработки запроса клиента.</summary>
public sealed record ErrorMessage(ErrorCode Code, string Message) : IMessage
{
    public PacketType Type => PacketType.Error;

    public void Write(PayloadWriter writer)
    {
        writer.WriteUInt16((ushort)Code);
        writer.WriteString(Message);
    }

    public static ErrorMessage Read(ref PayloadReader reader) =>
        new((ErrorCode)reader.ReadUInt16(), reader.ReadString());
}

/// <summary>S→C. Подтверждение запроса, у которого нет отдельного ответа (выход, приглашение и т.п.).</summary>
public sealed record AckMessage(PacketType RequestType, string Message) : IMessage
{
    public PacketType Type => PacketType.Ack;

    public void Write(PayloadWriter writer)
    {
        writer.WriteUInt16((ushort)RequestType);
        writer.WriteString(Message);
    }

    public static AckMessage Read(ref PayloadReader reader) =>
        new((PacketType)reader.ReadUInt16(), reader.ReadString());
}
