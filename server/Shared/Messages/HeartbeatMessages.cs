using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>
/// C↔S. Проверка живости соединения. Получатель обязан ответить <see cref="PongMessage"/>
/// с тем же <see cref="Timestamp"/> — так отправитель может посчитать RTT.
/// </summary>
public sealed record PingMessage(long Timestamp) : IMessage
{
    public PacketType Type => PacketType.Ping;

    public void Write(PayloadWriter writer) => writer.WriteInt64(Timestamp);

    public static PingMessage Read(ref PayloadReader reader) => new(reader.ReadInt64());
}

/// <summary>C↔S. Ответ на <see cref="PingMessage"/>.</summary>
public sealed record PongMessage(long Timestamp) : IMessage
{
    public PacketType Type => PacketType.Pong;

    public void Write(PayloadWriter writer) => writer.WriteInt64(Timestamp);

    public static PongMessage Read(ref PayloadReader reader) => new(reader.ReadInt64());
}
