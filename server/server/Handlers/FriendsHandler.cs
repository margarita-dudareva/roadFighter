using RoadFighter.Server.Services;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Handlers;

/// <summary>
/// Друзья и приглашения в комнату. Обработчик тонкий: принимает сообщение, зовёт <see cref="FriendService"/>
/// (там проверки и работа с БД) и превращает результат в ответ клиенту — либо данные, либо <c>Error</c> с кодом.
/// Дружба взаимная: заявка → согласие второго игрока → оба видят друг друга в списке.
/// </summary>
internal sealed class FriendsHandler(FriendService friends)
{
    /// <summary>
    /// Заявка в друзья по логину. Если второй игрок уже звал нас — дружба создаётся сразу (встречная заявка),
    /// иначе ему уходит <c>FriendRequest</c>, а нам — подтверждение «заявка отправлена».
    /// </summary>
    public async ValueTask HandleAddAsync(ClientSession session, AuthenticatedUser user, AddFriendMessage message, CancellationToken cancellationToken)
    {
        var result = await friends.AddAsync(user, message.Login, cancellationToken);
        if (result.Error is { } error)
        {
            session.Send(error.ToMessage());
            return;
        }

        var outcome = result.Value!;
        if (outcome.NewFriend is { } friend)
        {
            // Встречная заявка: дружба создана сразу. Сначала ответ на запрос, затем достижения.
            session.Send(new FriendUpdateMessage(friend));
            await friends.GrantFriendshipAchievementsAsync(user.UserId, friend.UserId, cancellationToken);
        }
        else
        {
            session.Send(new AckMessage(PacketType.AddFriend, $"Заявка отправлена: {outcome.Login}."));
        }
    }

    /// <summary>Входящие заявки, на которые игрок ещё не ответил.</summary>
    public async ValueTask HandleFriendRequestsAsync(ClientSession session, AuthenticatedUser user, CancellationToken cancellationToken) =>
        session.Send(new FriendRequestListMessage(await friends.ListRequestsAsync(user.UserId, cancellationToken)));

    /// <summary>Ответ на заявку: принять (появляется дружба и ачивка «первый друг») или отклонить.</summary>
    public async ValueTask HandleRespondAsync(ClientSession session, AuthenticatedUser user, RespondFriendRequestMessage message, CancellationToken cancellationToken)
    {
        var result = await friends.RespondAsync(user, message.FromUserId, message.Accept, cancellationToken);
        if (result.Error is { } error)
        {
            session.Send(error.ToMessage());
            return;
        }

        if (message.Accept)
        {
            session.Send(new FriendUpdateMessage(result.Value!));
            await friends.GrantFriendshipAchievementsAsync(user.UserId, message.FromUserId, cancellationToken);
        }
        else
        {
            session.Send(new AckMessage(PacketType.RespondFriendRequest, "Заявка отклонена."));
        }
    }

    /// <summary>Удаление из друзей — сразу у обоих.</summary>
    public async ValueTask HandleRemoveAsync(ClientSession session, AuthenticatedUser user, RemoveFriendMessage message, CancellationToken cancellationToken)
    {
        var result = await friends.RemoveAsync(user, message.Login, cancellationToken);
        session.Send(result.Error is { } error
            ? error.ToMessage()
            : new FriendRemovedMessage(result.Value!.UserId, result.Value.Login));
    }

    /// <summary>Список друзей с онлайн-статусом (онлайн берётся из <see cref="PresenceService"/>, а не из БД).</summary>
    public async ValueTask HandleListAsync(ClientSession session, AuthenticatedUser user, CancellationToken cancellationToken) =>
        session.Send(new FriendListMessage(await friends.ListAsync(user.UserId, cancellationToken)));

    /// <summary>Кто сейчас в сети — для списка «Игроки онлайн», откуда можно позвать в команду.</summary>
    public async ValueTask HandleOnlinePlayersAsync(ClientSession session, AuthenticatedUser user, CancellationToken cancellationToken) =>
        session.Send(new OnlinePlayersMessage(await friends.ListOnlinePlayersAsync(user.UserId, cancellationToken)));

    /// <summary>Поиск игрока по логину или id. Логины в БД зашифрованы, поэтому по логину ищем через его хэш, а не по тексту.</summary>
    public async ValueTask HandleFindPlayerAsync(ClientSession session, AuthenticatedUser user, FindPlayerMessage message, CancellationToken cancellationToken)
    {
        var result = await friends.FindPlayerAsync(user, message.Query, cancellationToken);
        session.Send(result.Error is { } error ? error.ToMessage() : result.Value!);
    }

    /// <summary>Приглашение в свою комнату: сервер проверяет, что комната есть и в ней есть место, и шлёт другу <c>RoomInvite</c>.</summary>
    public async ValueTask HandleInviteAsync(ClientSession session, AuthenticatedUser user, InviteToRoomMessage message, CancellationToken cancellationToken)
    {
        var error = await friends.InviteToRoomAsync(user, message.FriendLogin, cancellationToken);
        session.Send(error is not null
            ? error.ToMessage()
            : new AckMessage(PacketType.InviteToRoom, $"Приглашение отправлено: {message.FriendLogin.Trim()}."));
    }
}
