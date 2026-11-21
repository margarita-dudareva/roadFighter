using Microsoft.Extensions.Logging;
using RoadFighter.Server.Common;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Games;

/// <summary>
/// Игровая комната. У каждой комнаты свой игровой цикл (отдельная задача с таймером),
/// поэтому комнаты живут и ведут гонки независимо друг от друга.
/// Жизненный цикл: Waiting → Countdown → Racing → (итоги) → Waiting.
/// Всё состояние защищено своим замком <see cref="_sync"/>; сетевые отправки не блокируют
/// (только ставят пакеты в очередь сессии), поэтому их можно делать под замком.
/// </summary>
internal sealed class GameSession : IAsyncDisposable
{
    private readonly Lock _sync = new();
    private readonly List<RoomPlayer> _players = [];
    private readonly HashSet<long> _invited = [];
    private readonly List<(long UserId, int Score, int TimeMs)> _finishOrder = [];
    private readonly IRaceResultsRecorder _recorder;
    private readonly GameOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _cts = new();
    private Task _loop = Task.CompletedTask;
    private RoomStatus _status = RoomStatus.Waiting;
    private long _statusChangedAt;
    private bool _completionRequested;
    private bool _recordingResults;
    private long _hostUserId;
    private long _ticks;
    private int _seed;

    public GameSession(
        int id,
        string name,
        int maxPlayers,
        bool isPrivate,
        Track track,
        IRaceResultsRecorder recorder,
        GameOptions options,
        TimeProvider time,
        ILogger logger)
    {
        Id = id;
        Name = name;
        MaxPlayers = maxPlayers;
        IsPrivate = isPrivate;
        Track = track;
        _recorder = recorder;
        _options = options;
        _time = time;
        _logger = logger;
        _statusChangedAt = time.GetTimestamp();
    }

    public int Id { get; }

    public string Name { get; }

    public int MaxPlayers { get; }

    public bool IsPrivate { get; }

    public Track Track { get; private set; }

    /// <summary>Сколько тиков отработал игровой цикл (видно, что комната «живёт»).</summary>
    public long Ticks => Interlocked.Read(ref _ticks);

    public void Start() => _loop = Task.Run(() => RunAsync(_cts.Token));

    public RoomInfo GetInfo()
    {
        lock (_sync)
        {
            return BuildInfoLocked();
        }
    }

    public bool IsEmpty
    {
        get
        {
            lock (_sync)
            {
                return _players.Count == 0;
            }
        }
    }

    /// <param name="ignorePrivacy">Добавить в приватную комнату без приглашения (быстрый поиск).</param>
    public OperationError? TryAdd(RoomPlayer player, bool ignorePrivacy = false)
    {
        lock (_sync)
        {
            if (_status != RoomStatus.Waiting || _recordingResults)
            {
                return new OperationError(ErrorCode.InvalidRoomState, "В комнате идёт гонка — дождитесь её окончания.");
            }

            if (_players.Count >= MaxPlayers)
            {
                return new OperationError(ErrorCode.RoomFull, "Комната заполнена.");
            }

            if (IsPrivate && !ignorePrivacy && _players.Count > 0 && !_invited.Contains(player.UserId))
            {
                return new OperationError(ErrorCode.RoomAccessDenied, "Комната приватная — войти можно только по приглашению.");
            }

            _players.Add(player);
            _invited.Remove(player.UserId);
            if (_players.Count == 1)
            {
                _hostUserId = player.UserId;
            }

            BroadcastStateLocked();
            return null;
        }
    }

    /// <summary>Убирает игрока, если он в комнате именно через <paramref name="session"/>.</summary>
    public bool Remove(RoomPlayer player)
    {
        lock (_sync)
        {
            var index = _players.FindIndex(p => p.UserId == player.UserId && p.Session == player.Session);
            if (index < 0)
            {
                return false;
            }

            _players.RemoveAt(index);
            _finishOrder.RemoveAll(f => f.UserId == player.UserId);
            if (_players.Count == 0)
            {
                return true;
            }

            if (_hostUserId == player.UserId)
            {
                _hostUserId = _players[0].UserId;
            }

            if (_status == RoomStatus.Countdown && _players.Count < ProtocolConstants.MinPlayersPerRoom)
            {
                SetStatusLocked(RoomStatus.Waiting); // соперник ушёл до старта — отменяем отсчёт
            }
            else if (_status == RoomStatus.Racing && AllFinishedLocked())
            {
                _completionRequested = true;
            }

            BroadcastStateLocked();
            return true;
        }
    }

    public bool Contains(long userId)
    {
        lock (_sync)
        {
            return _players.Exists(p => p.UserId == userId);
        }
    }

    public void Invite(long userId)
    {
        lock (_sync)
        {
            _invited.Add(userId);
        }
    }

    public OperationError? SetTrack(long requestedBy, Track track)
    {
        lock (_sync)
        {
            if (requestedBy != _hostUserId)
                return new OperationError(ErrorCode.NotRoomHost, "Трассу выбирает хозяин комнаты.");
            if (_status != RoomStatus.Waiting || _recordingResults)
                return new OperationError(ErrorCode.InvalidRoomState, "Трассу можно сменить до начала заезда.");
            if (!Tracks.IsValid(track))
                return new OperationError(ErrorCode.InvalidRoomSettings, "Трасса от 1 до 6.");

            Track = track;
            BroadcastStateLocked();
            return null;
        }
    }

    /// <param name="force">Запуск сервером (быстрый поиск), без проверки на хоста.</param>
    public OperationError? StartCountdown(long requestedBy, bool force = false)
    {
        lock (_sync)
        {
            if (!force && requestedBy != _hostUserId)
            {
                return new OperationError(ErrorCode.NotRoomHost, "Запустить гонку может только хост комнаты.");
            }

            if (_status != RoomStatus.Waiting || _recordingResults)
            {
                return new OperationError(ErrorCode.InvalidRoomState, "Гонка уже запущена.");
            }

            if (_players.Count < ProtocolConstants.MinPlayersPerRoom)
            {
                return new OperationError(ErrorCode.NotEnoughPlayers, $"Нужно минимум {ProtocolConstants.MinPlayersPerRoom} игрока.");
            }

            _finishOrder.Clear();
            _completionRequested = false;
            _seed = Random.Shared.Next(); // у каждого заезда своя расстановка машин и грязи
            SetStatusLocked(RoomStatus.Countdown);
            BroadcastLocked(new GameCountdownMessage(Id, (int)Math.Ceiling(_options.CountdownDuration.TotalSeconds)));
            BroadcastStateLocked();
            _logger.LogInformation("Комната #{Room}: отсчёт перед стартом, игроков {Count}.", Id, _players.Count);
            return null;
        }
    }

    public OperationError? Finish(long userId, int score)
    {
        lock (_sync)
        {
            if (_status != RoomStatus.Racing)
            {
                return new OperationError(ErrorCode.InvalidRoomState, "Гонка сейчас не идёт.");
            }

            if (!_players.Exists(p => p.UserId == userId))
            {
                return new OperationError(ErrorCode.NotInRoom, "Вы не в этой комнате.");
            }

            if (_finishOrder.Exists(f => f.UserId == userId))
            {
                return new OperationError(ErrorCode.InvalidRoomState, "Вы уже финишировали.");
            }

            // Время заезда измеряет сервер (от сигнала «старт»), клиенту его доверять нельзя.
            var timeMs = (int)Math.Min(_time.GetElapsedTime(_statusChangedAt).TotalMilliseconds, int.MaxValue);
            _finishOrder.Add((userId, Math.Clamp(score, 0, _options.MaxScore), Math.Max(timeMs, 1)));
            if (AllFinishedLocked())
            {
                _completionRequested = true; // итоги подведёт игровой цикл на ближайшем тике
            }

            return null;
        }
    }

    /// <summary>
    /// Пересылает состояние машины игрока остальным игрокам комнаты. Только во время заезда и только
    /// осмысленные числа — иначе пакет молча отбрасывается (он приходит 20 раз в секунду, ошибки на каждый не нужны).
    /// </summary>
    public void RelayState(long userId, PlayerStateMessage state)
    {
        if (!float.IsFinite(state.Distance) || !float.IsFinite(state.CarX) || !float.IsFinite(state.Speed))
        {
            return;
        }

        lock (_sync)
        {
            if (_status != RoomStatus.Racing || !_players.Exists(p => p.UserId == userId))
            {
                return;
            }

            var packet = MessageSerializer.Serialize(
                new OpponentStateMessage(userId, state.Distance, state.CarX, state.Speed, state.Flags));
            foreach (var player in _players.Where(p => p.UserId != userId))
            {
                player.Session.Send(packet);
            }
        }
    }

    /// <summary>Сообщение в чат комнаты: получают все её игроки, включая отправителя. Работает в любом состоянии комнаты.</summary>
    public OperationError? Chat(long userId, string login, string text)
    {
        lock (_sync)
        {
            if (!_players.Exists(p => p.UserId == userId))
            {
                return new OperationError(ErrorCode.NotInRoom, "Вы не в этой комнате.");
            }

            BroadcastLocked(new RoomChatBroadcastMessage(Id, userId, login, text));
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        await _loop;
        _cts.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_options.TickInterval, _time);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                Interlocked.Increment(ref _ticks);
                if (Tick() is { } standings)
                {
                    await CompleteRaceAsync(standings, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Комната закрыта.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Комната #{Room}: сбой игрового цикла.", Id);
        }
    }

    /// <summary>Переходы состояния по времени. Возвращает итоговую таблицу, если гонка закончилась.</summary>
    private List<RaceStanding>? Tick()
    {
        lock (_sync)
        {
            var elapsed = _time.GetElapsedTime(_statusChangedAt);
            switch (_status)
            {
                case RoomStatus.Countdown when elapsed >= _options.CountdownDuration:
                    SetStatusLocked(RoomStatus.Racing);
                    BroadcastLocked(new RaceStartedMessage(Id, (int)_options.RaceTimeLimit.TotalSeconds, _seed));
                    BroadcastStateLocked();
                    return null;

                case RoomStatus.Racing when _completionRequested || elapsed >= _options.RaceTimeLimit:
                    var standings = BuildStandingsLocked();
                    _recordingResults = true;
                    _completionRequested = false;
                    _finishOrder.Clear();
                    SetStatusLocked(RoomStatus.Waiting);
                    return standings;

                default:
                    return null;
            }
        }
    }

    private async Task CompleteRaceAsync(List<RaceStanding> standings, CancellationToken cancellationToken)
    {
        IReadOnlyList<RaceResultEntry>? results = null;
        try
        {
            results = await _recorder.RecordAsync(Id, Track, standings, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // БД недоступна — итоги всё равно показываем, но без наград.
            _logger.LogError(ex, "Комната #{Room}: не удалось сохранить результаты гонки.", Id);
        }

        lock (_sync)
        {
            _recordingResults = false;
            BroadcastLocked(new RaceResultsMessage(
                Id,
                results ?? standings.Select(s => new RaceResultEntry(s.UserId, s.Login, s.Place, s.Score, s.Finished, 0, s.RaceTimeMs)).ToList()));
            BroadcastStateLocked();
        }

        _logger.LogInformation("Комната #{Room}: гонка завершена, победитель — {Winner}.", Id, standings[0].Login);

        if (results is not null)
        {
            try
            {
                await _recorder.GrantAchievementsAsync(results, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Комната #{Room}: не удалось выдать достижения.", Id);
            }
        }
    }

    private List<RaceStanding> BuildStandingsLocked()
    {
        var standings = new List<RaceStanding>(_players.Count);

        // Доехавшие — по убыванию счёта (при равенстве — кто раньше финишировал).
        foreach (var (userId, score, timeMs) in _finishOrder.OrderByDescending(f => f.Score))
        {
            var player = _players.Find(p => p.UserId == userId);
            if (player is not null)
            {
                standings.Add(new RaceStanding(userId, player.Login, standings.Count + 1, score, Finished: true, timeMs));
            }
        }

        foreach (var player in _players.Where(p => !_finishOrder.Exists(f => f.UserId == p.UserId)))
        {
            standings.Add(new RaceStanding(player.UserId, player.Login, standings.Count + 1, 0, Finished: false, RaceTimeMs: 0));
        }

        return standings;
    }

    private bool AllFinishedLocked() => _players.TrueForAll(p => _finishOrder.Exists(f => f.UserId == p.UserId));

    private void SetStatusLocked(RoomStatus status)
    {
        _status = status;
        _statusChangedAt = _time.GetTimestamp();
    }

    private RoomInfo BuildInfoLocked() =>
        new(Id, Name, _status, (byte)_players.Count, (byte)MaxPlayers, IsPrivate, _hostUserId, Track);

    private void BroadcastStateLocked() =>
        BroadcastLocked(new RoomStateMessage(
            BuildInfoLocked(),
            _players.Select(p => new RoomPlayerInfo(p.UserId, p.Login, p.UserId == _hostUserId)).ToList()));

    private void BroadcastLocked(IMessage message)
    {
        var packet = MessageSerializer.Serialize(message);
        foreach (var player in _players)
        {
            player.Session.Send(packet);
        }
    }
}
