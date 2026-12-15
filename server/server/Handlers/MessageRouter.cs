using RoadFighter.Server.Security;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Handlers;

/// <summary>
/// Точка входа для всех сообщений клиента:
/// <list type="number">
///   <item>до Hello разрешены только служебные сообщения;</item>
///   <item>для каждого <see cref="IAuthenticatedRequest"/> проверяется токен — без входа команда отклоняется;</item>
///   <item>сообщение передаётся профильному обработчику.</item>
/// </list>
/// </summary>
internal sealed class MessageRouter(
    ConnectionHandler connection,
    AuthHandler auth,
    ProfileHandler profile,
    FriendsHandler friends,
    LobbyHandler lobby,
    TokenService tokens) : IMessageHandler
{
    public async ValueTask HandleAsync(ClientSession session, IMessage message, CancellationToken cancellationToken)
    {
        if (!session.IsHandshakeCompleted && message is not (HelloMessage or PingMessage or PongMessage or DisconnectMessage))
        {
            session.Send(new ErrorMessage(ErrorCode.HandshakeRequired, "Сначала отправьте Hello."));
            return;
        }

        if (message is IAuthenticatedRequest request)
        {
            if (Authenticate(session, request.Token) is { } user)
            {
                await DispatchAuthenticatedAsync(session, user, request, cancellationToken);
            }

            return;
        }

        switch (message)
        {
            case HelloMessage hello:
                connection.HandleHello(session, hello);
                break;
            case PingMessage ping:
                connection.HandlePing(session, ping);
                break;
            case PongMessage pong:
                connection.HandlePong(session, pong);
                break;
            case EchoMessage echo:
                session.Send(echo);
                break;
            case DisconnectMessage disconnect:
                session.Disconnect($"клиент вышел: {disconnect.Reason}");
                break;
            case RegisterMessage register:
                await auth.HandleRegisterAsync(session, register, cancellationToken);
                break;
            case LoginMessage login:
                await auth.HandleLoginAsync(session, login, cancellationToken);
                break;
            default:
                session.Send(new ErrorMessage(ErrorCode.UnexpectedPacket, $"Пакет {message.Type} не должен приходить от клиента."));
                break;
        }
    }

    public ValueTask OnSessionClosedAsync(ClientSession session) => auth.OnSessionClosedAsync(session);

    /// <summary>Проверка токена на каждом запросе: он должен быть действующим и принадлежать этому соединению.</summary>
    private AuthenticatedUser? Authenticate(ClientSession session, string token)
    {
        if (session.User is not { } user)
        {
            session.Send(new ErrorMessage(ErrorCode.NotAuthenticated, "Требуется вход: отправьте Login или Register."));
            return null;
        }

        if (!string.Equals(token, user.Token, StringComparison.Ordinal) || tokens.Validate(token) != user.UserId)
        {
            session.Send(new ErrorMessage(ErrorCode.InvalidToken, "Токен недействителен или истёк — войдите заново."));
            return null;
        }

        return user;
    }

    private async ValueTask DispatchAuthenticatedAsync(
        ClientSession session,
        AuthenticatedUser user,
        IAuthenticatedRequest request,
        CancellationToken cancellationToken)
    {
        switch (request)
        {
            case LogoutMessage:
                await auth.HandleLogoutAsync(session);
                break;
            case ChatMessage chat:
                connection.HandleChat(session, user, chat);
                break;

            case GetProfileMessage:
                await profile.HandleGetProfileAsync(session, user, cancellationToken);
                break;
            case BuyUpgradeMessage buy:
                await profile.HandleBuyUpgradeAsync(session, user, buy, cancellationToken);
                break;
            case SelectSkinMessage select:
                await profile.HandleSelectSkinAsync(session, user, select, cancellationToken);
                break;
            case GetTrackRecordsMessage:
                await profile.HandleGetTrackRecordsAsync(session, cancellationToken);
                break;
            case GetTopScoresMessage top:
                await profile.HandleGetTopScoresAsync(session, top, cancellationToken);
                break;
            case GetTrackTopMessage trackTop:
                await profile.HandleGetTrackTopAsync(session, trackTop, cancellationToken);
                break;

            case AddFriendMessage add:
                await friends.HandleAddAsync(session, user, add, cancellationToken);
                break;
            case GetFriendRequestsMessage:
                await friends.HandleFriendRequestsAsync(session, user, cancellationToken);
                break;
            case RespondFriendRequestMessage respond:
                await friends.HandleRespondAsync(session, user, respond, cancellationToken);
                break;
            case RemoveFriendMessage remove:
                await friends.HandleRemoveAsync(session, user, remove, cancellationToken);
                break;
            case GetFriendsMessage:
                await friends.HandleListAsync(session, user, cancellationToken);
                break;
            case FindPlayerMessage find:
                await friends.HandleFindPlayerAsync(session, user, find, cancellationToken);
                break;
            case GetOnlinePlayersMessage:
                await friends.HandleOnlinePlayersAsync(session, user, cancellationToken);
                break;
            case InviteToRoomMessage invite:
                await friends.HandleInviteAsync(session, user, invite, cancellationToken);
                break;

            case ListRoomsMessage:
                lobby.HandleListRooms(session);
                break;
            case CreateRoomMessage create:
                await lobby.HandleCreateRoomAsync(session, user, create, cancellationToken);
                break;
            case JoinRoomMessage join:
                lobby.HandleJoinRoom(session, user, join);
                break;
            case LeaveRoomMessage:
                lobby.HandleLeaveRoom(session, user);
                break;
            case KickFromRoomMessage kick:
                lobby.HandleKick(session, user, kick);
                break;
            case RoomChatMessage chat:
                lobby.HandleRoomChat(session, user, chat);
                break;
            case SetRoomTrackMessage track:
                await lobby.HandleSetRoomTrackAsync(session, user, track, cancellationToken);
                break;
            case QuickMatchMessage quick:
                await lobby.HandleQuickMatchAsync(session, user, quick, cancellationToken);
                break;
            case CancelQuickMatchMessage:
                lobby.HandleCancelQuickMatch(session, user);
                break;
            case StartGameMessage:
                lobby.HandleStartGame(session, user);
                break;
            case GetLiveRacesMessage:
                lobby.HandleGetLiveRaces(session, user);
                break;
            case WatchRaceMessage watch:
                lobby.HandleWatchRace(session, user, watch);
                break;
            case StopWatchingRaceMessage stopWatching:
                lobby.HandleStopWatchingRace(session, stopWatching);
                break;
            case PlayerInputMessage input:
                lobby.HandlePlayerInput(user, input);
                break;

            default:
                session.Send(new ErrorMessage(ErrorCode.UnexpectedPacket, $"Запрос {request.Type} не поддерживается."));
                break;
        }
    }
}
