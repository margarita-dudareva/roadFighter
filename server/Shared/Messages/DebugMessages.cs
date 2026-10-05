using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C↔S. Сервер возвращает текст отправителю без изменений (отладка протокола).</summary>
public sealed record EchoMessage(string Text) : IMessage
{
    public PacketType Type => PacketType.Echo;

    public void Write(PayloadWriter writer) => writer.WriteString(Text);

    public static EchoMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>C→S. Сообщение в общий чат.</summary>
public sealed record ChatMessage(string Text) : IMessage
{
    public PacketType Type => PacketType.Chat;

    public void Write(PayloadWriter writer) => writer.WriteString(Text);

    public static ChatMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>S→C. Рассылка сообщения чата всем подключённым игрокам.</summary>
public sealed record ChatBroadcastMessage(int SenderId, string SenderName, string Text) : IMessage
{
    public PacketType Type => PacketType.ChatBroadcast;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(SenderId);
        writer.WriteString(SenderName);
        writer.WriteString(Text);
    }

    public static ChatBroadcastMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadString(), reader.ReadString());
}
