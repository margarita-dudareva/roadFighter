using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Handlers;

/// <summary>
/// Обработка входящих сообщений клиента. Вызывается из receive-цикла сессии,
/// поэтому должна быть быстрой и не блокирующей: ответы ставятся в очередь через
/// <see cref="ClientSession.Send(IMessage)"/>.
/// </summary>
internal interface IMessageHandler
{
    void Handle(ClientSession session, IMessage message);
}
