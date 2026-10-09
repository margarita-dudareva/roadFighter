using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Handlers;

/// <summary>
/// Обработка входящих сообщений клиента. Вызывается из receive-цикла сессии последовательно,
/// поэтому сообщения одного клиента обрабатываются строго по порядку. Ответы ставятся в
/// очередь через <see cref="ClientSession.Send(IMessage)"/>.
/// </summary>
internal interface IMessageHandler
{
    ValueTask HandleAsync(ClientSession session, IMessage message, CancellationToken cancellationToken);

    /// <summary>Соединение закрыто: освободить комнату, онлайн-статус, токен.</summary>
    ValueTask OnSessionClosedAsync(ClientSession session);
}
