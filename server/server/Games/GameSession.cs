using Microsoft.Extensions.Logging;
using RoadFighter.Server.Common;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Games;

/// <summary>
/// Игровая комната. У каждой комнаты свой игровой цикл (отдельная задача с таймером),
/// поэтому комнаты живут и ведут гонки независимо друг от друга.
/// Жизненный цикл: Waiting → Countdown → Racing → (итоги) → Waiting.
/// <para>
/// Во время заезда сервер — источник истины: каждый тик игрового цикла он делает шаг симуляции
/// (<see cref="RaceSimulation"/>) по вводу игроков и рассылает снапшот всех машин. Время заезда, финиш,
/// столкновения и очки считаются только здесь — клиент присылает лишь газ, тормоз и руль.
/// </para>
/// Всё состояние защищено своим замком <see cref="_sync"/>; сетевые отправки не блокируют
/// (только ставят пакеты в очередь сессии), поэтому их можно делать под замком.
/// </summary>
internal sealed class GameSession : IAsyncDisposable
{
    /// <summary>Id бота в заезде (у настоящих пользователей id положительные).</summary>
    public const long BotUserId = -1;
    public const string BotLogin = "Бот";

    private readonly Lock _sync = new();
    private readonly List<RoomPlayer> _players = [];
    /// <summary>Зрители заезда: получают те же снапшоты и итоги, что игроки, но ввода от них сервер не принимает.</summary>
    private readonly HashSet<ClientSession> _spectators = [];
    /// <summary>Кого хозяин позвал в приватную комнату — только они могут в неё войти.</summary>
    private readonly HashSet<long> _invited = [];
    /// <summary>Можно ли смотреть заезд: открытые комнаты и комнаты быстрого поиска — да, приватная команда — нет.</summary>
    private readonly bool _allowSpectators;
    private readonly IRaceResultsRecorder _recorder;
    private readonly GameOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _cts = new();
    private Task _loop = Task.CompletedTask;
    private RoomStatus _status = RoomStatus.Waiting;
    private long _statusChangedAt;
    private bool _recordingResults;
    private long _hostUserId;
    private long _ticks;
    private int _seed;
    private RaceSimulation? _race;
    private RaceStartedMessage? _raceStarted;
    private RaceCollisionLog? _collisionLog;

    public GameSession(
        int id,
        string name,
        int maxPlayers,
        bool isPrivate,
        bool allowSpectators,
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
        _allowSpectators = allowSpectators;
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

    /// <summary>Строка для списка «заезды онлайн», если заезд сейчас идёт и его можно смотреть; иначе null.</summary>
    public LiveRaceInfo? GetLiveRace()
    {
        lock (_sync)
        {
            return _allowSpectators && _players.Count > 0 && _race is { } race
                ? new LiveRaceInfo(Id, Track, race.Participants.Where(p => !p.Left).Select(p => p.Login).ToArray())
                : null;
        }
    }

    /// <summary>
    /// Подключает зрителя к идущему заезду. Зритель приходит посреди гонки, поэтому сразу получает
    /// <c>RaceStarted</c> (трасса, seed, участники — по ним клиент строит тот же мир) и текущий снапшот.
    /// Дальше рассылка в игровом цикле сама включает зрителей (<c>includeSpectators: true</c>).
    /// </summary>
    public bool TryWatch(ClientSession spectator)
    {
        lock (_sync)
        {
            if (!_allowSpectators || _players.Count == 0 || _race is null || _raceStarted is null)
                return false;

            _spectators.Add(spectator);
            spectator.Send(new RaceWatchStatusMessage(Id, true, string.Empty));
            spectator.Send(_raceStarted);
            spectator.Send(BuildSnapshotLocked());
            return true;
        }
    }

    /// <summary>Зритель ушёл — больше не шлём ему снапшоты этого заезда.</summary>
    public void StopWatching(ClientSession spectator)
    {
        lock (_sync)
            _spectators.Remove(spectator);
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

    /// <summary>Убирает игрока, если он в комнате именно через <paramref name="player"/>.Session.</summary>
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
            if (_race?.Find(player.UserId) is { } participant)
            {
                participant.Left = true; // его машина остаётся на трассе, но в итоги он не попадёт
            }

            if (_players.Count == 0)
            {
                return true;
            }

            if (_hostUserId == player.UserId)
            {
                _hostUserId = _players[0].UserId;
            }

            if (_status == RoomStatus.Countdown && _players.Count < MinPlayersToStart)
            {
                SetStatusLocked(RoomStatus.Waiting); // соперник ушёл до старта — отменяем отсчёт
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

    /// <summary>Одному можно стартовать, если включены боты — вторым участником будет компьютер.</summary>
    private int MinPlayersToStart => _options.BotsEnabled ? 1 : ProtocolConstants.MinPlayersPerRoom;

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

            if (_players.Count < MinPlayersToStart)
            {
                return new OperationError(ErrorCode.NotEnoughPlayers, $"Нужно минимум {ProtocolConstants.MinPlayersPerRoom} игрока.");
            }

            if (Track == Track.Countryside && _players.Count > ProtocolConstants.MinPlayersPerRoom)
                return new OperationError(ErrorCode.InvalidRoomSettings, "Погоня рассчитана на две машины.");

            _seed = Random.Shared.Next(); // у каждого заезда своя расстановка машин и грязи
            SetStatusLocked(RoomStatus.Countdown);
            BroadcastLocked(new GameCountdownMessage(Id, (int)Math.Ceiling(_options.CountdownDuration.TotalSeconds)));
            BroadcastStateLocked();
            _logger.LogInformation("Комната #{Room}: отсчёт перед стартом, игроков {Count}.", Id, _players.Count);
            return null;
        }
    }

    /// <summary>Ввод игрока на ближайшие тики. Вне заезда и от чужих — молча игнорируется (пакет приходит 30 раз в секунду).</summary>
    public void ApplyInput(long userId, PlayerInputMessage input)
    {
        if (input.Inputs.Count > PlayerInputMessage.MaxInputs)
        {
            return;
        }

        lock (_sync)
        {
            if (_status == RoomStatus.Racing && _race?.Find(userId) is { IsBot: false, Left: false } participant)
            {
                participant.AddInputs(input.FirstSeq, input.Inputs);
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
        _collisionLog?.LogSummary();
        lock (_sync)
        {
            foreach (var spectator in _spectators)
                spectator.Send(new RaceWatchStatusMessage(Id, false, "Заезд прерван."));
            _spectators.Clear();
        }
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

    /// <summary>Переходы состояния и шаг заезда. Возвращает итоговую таблицу, если гонка закончилась.</summary>
    private List<RaceStanding>? Tick()
    {
        lock (_sync)
        {
            switch (_status)
            {
                case RoomStatus.Countdown when _time.GetElapsedTime(_statusChangedAt) >= _options.CountdownDuration:
                    BeginRaceLocked();
                    return null;

                case RoomStatus.Racing when _race is not null:
                    _race.Step();
                    BroadcastLocked(BuildSnapshotLocked(), includeSpectators: true, realtime: true);
                    if (!_race.IsOver && (_race.Chase is not null || _race.Time < _options.RaceTimeLimit.TotalSeconds))
                    {
                        return null;
                    }

                    var standings = BuildStandingsLocked();
                    _collisionLog?.LogSummary();
                    _collisionLog = null;
                    _recordingResults = true;
                    _race = null;
                    _raceStarted = null;
                    SetStatusLocked(RoomStatus.Waiting);
                    return standings;

                default:
                    return null;
            }
        }
    }

    private void BeginRaceLocked()
    {
        var layout = TrackLayout.For(Track, _options.TrackPieces);
        _race = new RaceSimulation(layout, _seed);
        foreach (var player in _players)
        {
            _race.AddPlayer(player.UserId, player.Login,
                CarUpgrades.Apply(CarStats.Base, player.Session.User?.Upgrades ?? UpgradeLevels.None));
        }

        if (_players.Count < ProtocolConstants.MinPlayersPerRoom)
        {
            var botStats = CarStats.Base with { MaxSpeed = CarStats.Base.MaxSpeed * _options.BotSpeedFactor };
            _race.AddBot(BotUserId, BotLogin, botStats);
        }

        _collisionLog = new RaceCollisionLog(_logger, _race.Participants);
        SetStatusLocked(RoomStatus.Racing);
        _raceStarted = new RaceStartedMessage(
            Id,
            layout.HasWolfChase ? 0 : (int)_options.RaceTimeLimit.TotalSeconds,
            _seed,
            Track,
            layout.TrackPieces,
            RaceRules.TickRate,
            _race.Participants
                .Select(p => new RaceParticipantInfo(p.Id, p.Login, p.IsBot,
                    p.Racer.Stats.MaxSpeed, p.Racer.Stats.Acceleration, p.Racer.Stats.SteerSpeed,
                    _players.Find(player => player.UserId == p.Id)?.Session.User?.SkinNumber ?? CarSkins.Starter))
                .ToList());
        BroadcastLocked(_raceStarted);
        BroadcastStateLocked();
    }

    private RaceSnapshotMessage BuildSnapshotLocked() =>
        new(Id, _race!.Tick, _race.Participants
            .Where(p => _race.Chase is null || !p.Left)
            .Select(p => new RacerSnapshotEntry(p.Id, p.LastProcessedSeq, p.Racer.Capture()))
            .ToList(), _race.Chase);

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
                results ?? standings.Select(s => new RaceResultEntry(s.UserId, s.Login, s.Place, s.Score, s.Finished, 0, s.RaceTimeMs,
                    s.Driving.CoinsCollected, s.Driving.CoinsTotal, s.Driving.BolideCaught)).ToList()),
                includeSpectators: true);
            _spectators.Clear();
            BroadcastStateLocked();
        }

        if (Track == Track.Countryside)
        {
            _logger.LogInformation("Комната #{Room}: погоня завершена.", Id);
        }
        else if (standings.Count > 0)
        {
            _logger.LogInformation("Комната #{Room}: гонка завершена, победитель — {Winner}.", Id, standings[0].Login);
        }

        if (results is not null)
        {
            try
            {
                await _recorder.GrantAchievementsAsync(standings, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Комната #{Room}: не удалось выдать достижения.", Id);
            }
        }
    }

    /// <summary>
    /// Места: доехавшие — по времени заезда, за ними не доехавшие — кто дальше уехал.
    /// Вышедшие из комнаты во время заезда в итоги не попадают.
    /// </summary>
    private List<RaceStanding> BuildStandingsLocked()
    {
        var standings = new List<RaceStanding>();
        var participants = _race!.Participants.Where(p => !p.Left).ToList();

        foreach (var p in participants.Where(p => p.Racer.Finished).OrderBy(p => p.Racer.RaceTime))
        {
            var timeMs = Math.Max(1, (int)Math.Round(p.Racer.RaceTime * 1000));
            standings.Add(new RaceStanding(p.Id, p.Login, _race.Chase is not null ? 1 : standings.Count + 1,
                p.Racer.Score, Finished: true, timeMs, DrivingStats(p), Cooperative: _race.Chase is not null));
        }

        foreach (var p in participants.Where(p => !p.Racer.Finished).OrderByDescending(p => p.Racer.Distance))
        {
            standings.Add(new RaceStanding(p.Id, p.Login, standings.Count + 1, 0, Finished: false, RaceTimeMs: 0,
                DrivingStats(p)));
        }

        return standings;
    }

    private static RaceDrivingStats DrivingStats(RaceParticipant participant) =>
        new(participant.Racer.Hits, participant.Racer.Skids, participant.LongestCleanDrivingTicks,
            participant.Racer.CoinsCollected, participant.Racer.World.Coins.Count, participant.Racer.BolideCaught);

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

    /// <param name="realtime">Снапшот: по UDP тем, у кого он работает (потерю восполнит следующий тик), остальным — по TCP.</param>
    private void BroadcastLocked(IMessage message, bool includeSpectators = false, bool realtime = false)
    {
        var packet = MessageSerializer.Serialize(message);
        var recipients = _players.Select(p => p.Session);
        if (includeSpectators)
            recipients = recipients.Concat(_spectators);

        foreach (var session in recipients)
        {
            if (realtime)
                session.SendRealtime(packet);
            else
                session.Send(packet);
        }
    }
}
