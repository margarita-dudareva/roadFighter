using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>
/// Типизированное сообщение протокола. Каждая реализация также содержит
/// статический метод <c>Read(ref PayloadReader)</c>, который регистрируется в
/// <see cref="MessageSerializer"/>.
/// </summary>
public interface IMessage
{
    PacketType Type { get; }

    void Write(PayloadWriter writer);
}

/// <summary>
/// Запрос, доступный только после входа. Первое поле payload — токен сессии из
/// <see cref="AuthSuccessMessage"/>; сервер проверяет его на каждом таком запросе.
/// </summary>
public interface IAuthenticatedRequest : IMessage
{
    string Token { get; }
}
