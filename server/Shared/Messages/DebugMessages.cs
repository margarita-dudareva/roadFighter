using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C↔S. Сервер возвращает текст отправителю без изменений (отладка протокола, доступно без входа).</summary>
public sealed record EchoMessage(string Text) : IMessage
{
    public PacketType Type => PacketType.Echo;

    public void Write(PayloadWriter writer) => writer.WriteString(Text);

    public static EchoMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>C→S. Сообщение в общий чат.</summary>
public sealed record ChatMessage(string Token, string Text) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.Chat;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteString(Text);
    }

    public static ChatMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadString());
}

/// <summary>S→C. Рассылка сообщения чата всем вошедшим игрокам.</summary>
public sealed record ChatBroadcastMessage(long SenderId, string SenderLogin, string Text) : IMessage
{
    public PacketType Type => PacketType.ChatBroadcast;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(SenderId);
        writer.WriteString(SenderLogin);
        writer.WriteString(Text);
    }

    public static ChatBroadcastMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadString(), reader.ReadString());
}
