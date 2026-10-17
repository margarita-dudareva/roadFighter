using RoadFighter.Server.Common;
using RoadFighter.Server.Games;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Handlers;

/// <summary>Лобби: список комнат, создание/вход/выход, быстрый поиск, старт и финиш гонки.</summary>
internal sealed class LobbyHandler(GameManager games)
{
    public void HandleListRooms(ClientSession session) =>
        session.Send(new RoomListMessage(games.ListPublicRooms()));

    public void HandleCreateRoom(ClientSession session, AuthenticatedUser user, CreateRoomMessage message)
    {
        // При успехе игрок получит RoomState от самой комнаты.
        var result = games.CreateRoom(Player(session, user), message.Name, message.MaxPlayers, message.IsPrivate, message.Track);
        SendIfError(session, result.Error);
    }

    public void HandleJoinRoom(ClientSession session, AuthenticatedUser user, JoinRoomMessage message) =>
        SendIfError(session, games.JoinRoom(Player(session, user), message.RoomId));

    public void HandleLeaveRoom(ClientSession session, AuthenticatedUser user) =>
        SendIfError(session, games.LeaveRoom(Player(session, user), "вы вышли из комнаты"));

    public void HandleKick(ClientSession session, AuthenticatedUser user, KickFromRoomMessage message)
    {
        var error = games.KickPlayer(user.UserId, message.UserId);
        session.Send(error is not null
            ? error.ToMessage()
            : new AckMessage(PacketType.KickFromRoom, "Игрок удалён из команды."));
    }

    public void HandleQuickMatch(ClientSession session, AuthenticatedUser user, QuickMatchMessage message)
    {
        var result = games.EnqueueQuickMatch(Player(session, user), message.Track);
        if (result.Error is { } error)
        {
            session.Send(error.ToMessage());
        }
        else if (result.Value is null)
        {
            session.Send(new AckMessage(PacketType.QuickMatch, "Поиск соперника..."));
        }
    }

    public void HandleCancelQuickMatch(ClientSession session, AuthenticatedUser user) =>
        session.Send(games.CancelQuickMatch(Player(session, user))
            ? new AckMessage(PacketType.CancelQuickMatch, "Поиск отменён.")
            : new ErrorMessage(ErrorCode.InvalidRoomState, "Вы не в очереди быстрого поиска."));

    public void HandleStartGame(ClientSession session, AuthenticatedUser user)
    {
        var room = games.GetRoomOf(user.UserId);
        SendIfError(session, room is null ? NotInRoom() : room.StartCountdown(user.UserId));
    }

    public void HandleFinishRace(ClientSession session, AuthenticatedUser user, FinishRaceMessage message)
    {
        var room = games.GetRoomOf(user.UserId);
        var error = room is null ? NotInRoom() : room.Finish(user.UserId, message.Score);
        session.Send(error is not null
            ? error.ToMessage()
            : new AckMessage(PacketType.FinishRace, "Финиш засчитан, ждём остальных."));
    }

    private static RoomPlayer Player(ClientSession session, AuthenticatedUser user) => new(user.UserId, user.Login, session);

    private static OperationError NotInRoom() => new(ErrorCode.NotInRoom, "Вы не в комнате.");

    private static void SendIfError(ClientSession session, OperationError? error)
    {
        if (error is not null)
        {
            session.Send(error.ToMessage());
        }
    }
}
