using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoadFighter.Server.Common;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Games;

/// <summary>
/// Менеджер игр: все комнаты (<see cref="GameSession"/>), кто в какой комнате, очередь быстрого поиска.
/// Замок менеджера защищает только «кто где»; игровое состояние каждой комнаты — под её собственным
/// замком. Порядок захвата всегда менеджер → комната, поэтому взаимных блокировок нет.
/// </summary>
internal sealed class GameManager(
    IRaceResultsRecorder recorder,
    IOptions<GameOptions> options,
    TimeProvider time,
    ILoggerFactory loggerFactory) : IAsyncDisposable
{
    private readonly Lock _sync = new();
    private readonly Dictionary<int, GameSession> _rooms = [];
    private readonly Dictionary<long, (GameSession Room, RoomPlayer Player)> _membership = [];
    private readonly Dictionary<ClientSession, int> _watching = [];
    private readonly List<RoomPlayer> _quickMatchQueue = [];
    private readonly Dictionary<long, Track> _quickMatchTracks = [];
    private readonly Dictionary<long, long> _quickMatchTickets = [];
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ILogger _logger = loggerFactory.CreateLogger<GameManager>();
    private int _lastRoomId;
    private long _lastTicket;

    public int RoomCount
    {
        get
        {
            lock (_sync)
            {
                return _rooms.Count;
            }
        }
    }

    /// <summary>Открытые комнаты (приватные и комнаты быстрого поиска не показываются).</summary>
    public IReadOnlyList<RoomInfo> ListPublicRooms()
    {
        lock (_sync)
        {
            return _rooms.Values.Where(r => !r.IsPrivate).OrderBy(r => r.Id).Select(r => r.GetInfo()).ToList();
        }
    }

    public GameSession? FindRoom(int roomId)
    {
        lock (_sync)
        {
            return _rooms.GetValueOrDefault(roomId);
        }
    }

    public IReadOnlyList<LiveRaceInfo> ListLiveRaces(long viewerId)
    {
        lock (_sync)
        {
            var ownRoom = _membership.TryGetValue(viewerId, out var membership) ? membership.Room : null;
            return _rooms.Values.Where(room => room != ownRoom)
                .Select(room => room.GetLiveRace()).OfType<LiveRaceInfo>().ToList();
        }
    }

    public void WatchRace(RoomPlayer viewer, int roomId)
    {
        lock (_sync)
        {
            var session = viewer.Session;
            if (_membership.TryGetValue(viewer.UserId, out var membership) && membership.Room.Id == roomId)
            {
                session.Send(new RaceWatchStatusMessage(roomId, false, "Вы уже участвуете в этой комнате."));
                return;
            }

            if (!_rooms.TryGetValue(roomId, out var room) || !room.TryWatch(session))
            {
                session.Send(new RaceWatchStatusMessage(roomId, false, "Заезд больше недоступен для просмотра."));
                return;
            }

            if (_watching.TryGetValue(session, out var previousRoomId) && previousRoomId != roomId)
                _rooms.GetValueOrDefault(previousRoomId)?.StopWatching(session);
            _watching[session] = roomId;
        }
    }

    public void StopWatching(ClientSession session, int roomId)
    {
        lock (_sync)
        {
            if (_watching.TryGetValue(session, out var current) && current == roomId)
                StopWatchingLocked(session);
        }
    }

    private void StopWatchingLocked(ClientSession session)
    {
        if (_watching.Remove(session, out var roomId))
            _rooms.GetValueOrDefault(roomId)?.StopWatching(session);
    }

    public GameSession? GetRoomOf(long userId)
    {
        lock (_sync)
        {
            return _membership.TryGetValue(userId, out var membership) ? membership.Room : null;
        }
    }

    public Result<GameSession> CreateRoom(RoomPlayer host, string name, int maxPlayers, bool isPrivate, Track track)
    {
        name = name.Trim();
        if (name.Length == 0)
        {
            name = $"Комната {host.Login}";
        }

        if (name.Length > ProtocolConstants.MaxRoomNameLength
            || maxPlayers is < ProtocolConstants.MinPlayersPerRoom or > ProtocolConstants.MaxPlayersPerRoom
            || !Tracks.IsValid(track))
        {
            return Result<GameSession>.Fail(
                ErrorCode.InvalidRoomSettings,
                $"Название до {ProtocolConstants.MaxRoomNameLength} символов, игроков от {ProtocolConstants.MinPlayersPerRoom} до {ProtocolConstants.MaxPlayersPerRoom}, трасса от 1 до 6.");
        }

        lock (_sync)
        {
            if (EnsureFreeLocked(host.UserId) is { } error)
            {
                return error;
            }

            var room = CreateRoomLocked(name, maxPlayers, isPrivate, track);
            room.TryAdd(host);
            _membership[host.UserId] = (room, host);
            return Result<GameSession>.Ok(room);
        }
    }

    public OperationError? JoinRoom(RoomPlayer player, int roomId)
    {
        lock (_sync)
        {
            if (EnsureFreeLocked(player.UserId) is { } error)
            {
                return error;
            }

            if (!_rooms.TryGetValue(roomId, out var room))
            {
                return new OperationError(ErrorCode.RoomNotFound, $"Комната #{roomId} не найдена.");
            }

            if (room.TryAdd(player) is { } joinError)
            {
                return joinError;
            }

            _membership[player.UserId] = (room, player);
            return null;
        }
    }

    public OperationError? LeaveRoom(RoomPlayer player, string reason)
    {
        GameSession? closedRoom = null;
        lock (_sync)
        {
            if (!_membership.TryGetValue(player.UserId, out var membership) || membership.Player.Session != player.Session)
            {
                return new OperationError(ErrorCode.NotInRoom, "Вы не в комнате.");
            }

            _membership.Remove(player.UserId);
            var room = membership.Room;
            room.Remove(membership.Player);
            if (room.IsEmpty)
            {
                _rooms.Remove(room.Id);
                closedRoom = room;
            }

            player.Session.Send(new RoomLeftMessage(room.Id, reason));
        }

        if (closedRoom is not null)
        {
            _logger.LogInformation("Комната #{Room} закрыта (пуста). Комнат: {Count}.", closedRoom.Id, RoomCount);
            _ = closedRoom.DisposeAsync().AsTask();
        }

        return null;
    }

    /// <summary>Хозяин удаляет игрока из своей комнаты. Игрок получает <c>RoomLeft</c>, остальные — обновлённое состояние комнаты.</summary>
    public OperationError? KickPlayer(long hostUserId, long targetUserId)
    {
        lock (_sync)
        {
            if (!_membership.TryGetValue(hostUserId, out var hostMembership))
            {
                return new OperationError(ErrorCode.NotInRoom, "Вы не в комнате.");
            }

            var room = hostMembership.Room;
            var info = room.GetInfo();
            if (info.HostUserId != hostUserId)
            {
                return new OperationError(ErrorCode.NotRoomHost, "Удалять игроков может только хост комнаты.");
            }

            if (targetUserId == hostUserId)
            {
                return new OperationError(ErrorCode.InvalidRoomState, "Себя удалить нельзя — выйдите из комнаты.");
            }

            if (!_membership.TryGetValue(targetUserId, out var targetMembership) || targetMembership.Room != room)
            {
                return new OperationError(ErrorCode.NotInRoom, "Этого игрока нет в вашей комнате.");
            }

            if (info.Status != RoomStatus.Waiting)
            {
                return new OperationError(ErrorCode.InvalidRoomState, "Во время гонки удалять игроков нельзя.");
            }

            _membership.Remove(targetUserId);
            room.Remove(targetMembership.Player);
            targetMembership.Player.Session.Send(new RoomLeftMessage(room.Id, "хозяин удалил вас из команды"));
            return null;
        }
    }

    /// <summary>
    /// Быстрый поиск. Если в очереди кто-то есть — берём случайного соперника, создаём комнату
    /// и сразу запускаем отсчёт. Иначе ставим игрока в очередь.
    /// </summary>
    /// <returns>Созданная комната или <c>null</c>, если игрок поставлен в очередь.</returns>
    public Result<GameSession?> EnqueueQuickMatch(RoomPlayer player, Track track)
    {
        if (!Tracks.IsValid(track))
        {
            return Result<GameSession?>.Fail(ErrorCode.InvalidRoomSettings, "Трасса от 1 до 6.");
        }

        lock (_sync)
        {
            if (EnsureFreeLocked(player.UserId) is { } error)
            {
                return error;
            }

            var opponents = _quickMatchQueue.Where(p => _quickMatchTracks[p.UserId] == track).ToArray();
            if (opponents.Length == 0)
            {
                _quickMatchQueue.Add(player);
                _quickMatchTracks[player.UserId] = track;
                var ticket = _quickMatchTickets[player.UserId] = ++_lastTicket;
                if (options.Value.BotsEnabled && options.Value.QuickMatchBotDelay != Timeout.InfiniteTimeSpan)
                {
                    _ = OfferBotAsync(player, ticket);
                }

                return Result<GameSession?>.Ok(null);
            }

            var opponent = opponents[Random.Shared.Next(opponents.Length)];
            _quickMatchQueue.Remove(opponent);
            _quickMatchTracks.Remove(opponent.UserId);
            _quickMatchTickets.Remove(opponent.UserId);

            var room = CreateRoomLocked("Быстрая игра", ProtocolConstants.MinPlayersPerRoom, isPrivate: true, track, isMatchmaking: true);
            foreach (var member in new[] { opponent, player })
            {
                room.TryAdd(member, ignorePrivacy: true);
                _membership[member.UserId] = (room, member);
            }

            room.StartCountdown(player.UserId, force: true);
            _logger.LogInformation("Быстрый поиск: {First} против {Second} в комнате #{Room}.", opponent.Login, player.Login, room.Id);
            return Result<GameSession?>.Ok(room);
        }
    }

    public bool CancelQuickMatch(RoomPlayer player)
    {
        lock (_sync)
        {
            var removed = _quickMatchQueue.RemoveAll(p => p.UserId == player.UserId && p.Session == player.Session) > 0;
            if (removed)
            {
                _quickMatchTracks.Remove(player.UserId);
                _quickMatchTickets.Remove(player.UserId);
            }

            return removed;
        }
    }

    /// <summary>
    /// Соперник так и не нашёлся за <see cref="GameOptions.QuickMatchBotDelay"/> — игрок едет против бота.
    /// <paramref name="ticket"/> отличает эту постановку в очередь от более поздних (игрок мог отменить поиск и встать снова).
    /// </summary>
    private async Task OfferBotAsync(RoomPlayer player, long ticket)
    {
        try
        {
            await Task.Delay(options.Value.QuickMatchBotDelay, time, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return; // сервер останавливается
        }

        lock (_sync)
        {
            if (!_quickMatchTickets.TryGetValue(player.UserId, out var current) || current != ticket)
            {
                return; // уже нашёлся соперник или поиск отменён
            }

            _quickMatchQueue.RemoveAll(p => p.UserId == player.UserId);
            var track = _quickMatchTracks[player.UserId];
            _quickMatchTracks.Remove(player.UserId);
            _quickMatchTickets.Remove(player.UserId);

            var room = CreateRoomLocked("Игра с ботом", ProtocolConstants.MinPlayersPerRoom, isPrivate: true, track, isMatchmaking: true);
            room.TryAdd(player, ignorePrivacy: true);
            _membership[player.UserId] = (room, player);
            room.StartCountdown(player.UserId, force: true);
            _logger.LogInformation("Быстрый поиск: {Player} не дождался соперника — играет с ботом в комнате #{Room}.", player.Login, room.Id);
        }
    }

    /// <summary>Игрок отключился или вышел из аккаунта: убираем его из очереди и комнаты.</summary>
    public void OnPlayerLeft(RoomPlayer player)
    {
        lock (_sync)
            StopWatchingLocked(player.Session);
        CancelQuickMatch(player);
        LeaveRoom(player, "отключение");
    }

    public async ValueTask DisposeAsync()
    {
        await _lifetime.CancelAsync();
        GameSession[] rooms;
        lock (_sync)
        {
            rooms = [.. _rooms.Values];
            _rooms.Clear();
            _membership.Clear();
            _watching.Clear();
            _quickMatchQueue.Clear();
            _quickMatchTracks.Clear();
            _quickMatchTickets.Clear();
        }

        foreach (var room in rooms)
        {
            await room.DisposeAsync();
        }
    }

    private OperationError? EnsureFreeLocked(long userId)
    {
        if (_membership.ContainsKey(userId))
        {
            return new OperationError(ErrorCode.AlreadyInRoom, "Вы уже в комнате — сначала выйдите из неё.");
        }

        if (_quickMatchQueue.Exists(p => p.UserId == userId))
        {
            return new OperationError(ErrorCode.AlreadySearching, "Идёт быстрый поиск — сначала отмените его.");
        }

        return null;
    }

    private GameSession CreateRoomLocked(string name, int maxPlayers, bool isPrivate, Track track, bool isMatchmaking = false)
    {
        var id = ++_lastRoomId;
        var room = new GameSession(
            id,
            name,
            maxPlayers,
            isPrivate,
            allowSpectators: !isPrivate || isMatchmaking,
            track,
            recorder,
            options.Value,
            time,
            loggerFactory.CreateLogger<GameSession>());
        _rooms.Add(id, room);
        room.Start();
        _logger.LogInformation("Создана комната #{Room} «{Name}». Комнат: {Count}.", id, name, _rooms.Count);
        return room;
    }
}
