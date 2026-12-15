using RoadFighter.Server.Common;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Handlers;

/// <summary>Лобби: список комнат, создание/вход/выход, быстрый поиск, чат комнаты, старт гонки и ввод игроков.</summary>
internal sealed class LobbyHandler(GameManager games, ScoreRepository scores)
{
    public void HandleListRooms(ClientSession session) =>
        session.Send(new RoomListMessage(games.ListPublicRooms()));

    public void HandleGetLiveRaces(ClientSession session, AuthenticatedUser user) =>
        session.Send(new LiveRacesMessage(games.ListLiveRaces(user.UserId)));

    public void HandleWatchRace(ClientSession session, AuthenticatedUser user, WatchRaceMessage message) =>
        games.WatchRace(Player(session, user), message.RoomId);

    public void HandleStopWatchingRace(ClientSession session, StopWatchingRaceMessage message) =>
        games.StopWatching(session, message.RoomId);

    public async ValueTask HandleCreateRoomAsync(ClientSession session, AuthenticatedUser user, CreateRoomMessage message,
        CancellationToken cancellationToken)
    {
        if (await TrackLockedAsync(user, message.Track, cancellationToken) is { } locked)
        {
            session.Send(locked.ToMessage());
            return;
        }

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

    public async ValueTask HandleQuickMatchAsync(ClientSession session, AuthenticatedUser user, QuickMatchMessage message,
        CancellationToken cancellationToken)
    {
        if (await TrackLockedAsync(user, message.Track, cancellationToken) is { } locked)
        {
            session.Send(locked.ToMessage());
            return;
        }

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

    public async ValueTask HandleSetRoomTrackAsync(ClientSession session, AuthenticatedUser user, SetRoomTrackMessage message,
        CancellationToken cancellationToken)
    {
        if (await TrackLockedAsync(user, message.Track, cancellationToken) is { } locked)
        {
            session.Send(locked.ToMessage());
            return;
        }

        var room = games.GetRoomOf(user.UserId);
        SendIfError(session, room is null ? NotInRoom() : room.SetTrack(user.UserId, message.Track));
    }

    /// <summary>Ввод игрока — в симуляцию его комнаты. Ответа нет ни при успехе, ни при ошибке.</summary>
    public void HandlePlayerInput(AuthenticatedUser user, PlayerInputMessage message) =>
        games.GetRoomOf(user.UserId)?.ApplyInput(user.UserId, message);

    public void HandleRoomChat(ClientSession session, AuthenticatedUser user, RoomChatMessage message)
    {
        var text = ChatGuard.Clean(message.Text);
        var room = games.GetRoomOf(user.UserId);
        if (room is not null && session.Chat.Check(ChatChannel.Room, text) is { } rejected)
        {
            session.Send(rejected.ToMessage());
            return;
        }

        SendIfError(session, room is null ? NotInRoom() : room.Chat(user.UserId, user.Login, text));
    }

    /// <summary>
    /// «Сельскую местность» выбирает (создаёт комнату, ставит трассу, ищет соперника) только тот, кто прошёл
    /// <see cref="Tracks.CountrysideUnlockTracks"/> других трасс. Войти в такую комнату к другу можно и без этого.
    /// </summary>
    private async ValueTask<OperationError?> TrackLockedAsync(AuthenticatedUser user, Track track, CancellationToken cancellationToken)
    {
        if (track != Track.Countryside)
            return null;

        var left = Tracks.TracksLeftToUnlock(await scores.GetFinishedTracksAsync(user.UserId, cancellationToken));
        return left == 0
            ? null
            : new OperationError(ErrorCode.TrackLocked,
                $"«{Tracks.Name(Track.Countryside)}» откроется после финиша на {Tracks.CountrysideUnlockTracks} других трассах — осталось {left}.");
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
