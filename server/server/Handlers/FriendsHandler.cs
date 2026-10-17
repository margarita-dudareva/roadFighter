using RoadFighter.Server.Services;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Handlers;

/// <summary>Друзья и приглашения в комнату.</summary>
internal sealed class FriendsHandler(FriendService friends)
{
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

    public async ValueTask HandleFriendRequestsAsync(ClientSession session, AuthenticatedUser user, CancellationToken cancellationToken) =>
        session.Send(new FriendRequestListMessage(await friends.ListRequestsAsync(user.UserId, cancellationToken)));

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

    public async ValueTask HandleRemoveAsync(ClientSession session, AuthenticatedUser user, RemoveFriendMessage message, CancellationToken cancellationToken)
    {
        var result = await friends.RemoveAsync(user, message.Login, cancellationToken);
        session.Send(result.Error is { } error
            ? error.ToMessage()
            : new FriendRemovedMessage(result.Value!.UserId, result.Value.Login));
    }

    public async ValueTask HandleListAsync(ClientSession session, AuthenticatedUser user, CancellationToken cancellationToken) =>
        session.Send(new FriendListMessage(await friends.ListAsync(user.UserId, cancellationToken)));

    public async ValueTask HandleOnlinePlayersAsync(ClientSession session, AuthenticatedUser user, CancellationToken cancellationToken) =>
        session.Send(new OnlinePlayersMessage(await friends.ListOnlinePlayersAsync(user.UserId, cancellationToken)));

    public async ValueTask HandleFindPlayerAsync(ClientSession session, AuthenticatedUser user, FindPlayerMessage message, CancellationToken cancellationToken)
    {
        var result = await friends.FindPlayerAsync(user, message.Query, cancellationToken);
        session.Send(result.Error is { } error ? error.ToMessage() : result.Value!);
    }

    public async ValueTask HandleInviteAsync(ClientSession session, AuthenticatedUser user, InviteToRoomMessage message, CancellationToken cancellationToken)
    {
        var error = await friends.InviteToRoomAsync(user, message.FriendLogin, cancellationToken);
        session.Send(error is not null
            ? error.ToMessage()
            : new AckMessage(PacketType.InviteToRoom, $"Приглашение отправлено: {message.FriendLogin.Trim()}."));
    }
}
