using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>
/// C→S по UDP. Привязать UDP-адрес клиента к его TCP-сессии (по токену входа). Клиент шлёт раз в секунду —
/// это и привязка, и keep-alive для NAT. <paramref name="Confirmed"/> = клиент уже получал <see cref="UdpWelcomeMessage"/>,
/// то есть путь сервер → клиент работает и снапшоты можно слать по UDP.
/// </summary>
public sealed record UdpHelloMessage(string Token, bool Confirmed) : IMessage
{
    public PacketType Type => PacketType.UdpHello;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteBool(Confirmed);
    }

    public static UdpHelloMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadBool());
}

/// <summary>S→C по UDP. Ответ на каждый <see cref="UdpHelloMessage"/> с верным токеном: адрес привязан.</summary>
public sealed record UdpWelcomeMessage : IMessage
{
    public PacketType Type => PacketType.UdpWelcome;

    public void Write(PayloadWriter writer)
    {
    }

    public static UdpWelcomeMessage Read(ref PayloadReader reader) => new();
}
