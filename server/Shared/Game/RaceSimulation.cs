namespace RoadFighter.Shared.Game;

/// <summary>
/// Участник заезда: игрок (его ввод приходит по сети) или бот. Ввод пронумерован: клиент шлёт каждый тик
/// последние несколько вводов (на случай потерь), симуляция берёт по одному новому за тик. Если ввода
/// нет (пакет опоздал) — повторяет последний.
/// </summary>
public sealed class RaceParticipant
{
    /// <summary>Сколько вводов может ждать своей очереди: больше — значит клиент убежал вперёд, старые выбрасываем.</summary>
    public const int MaxBufferedInputs = 8;

    private readonly Queue<(int Seq, RaceInput Input)> _inputs = new();
    private int _lastReceivedSeq;
    private RaceInput _lastInput;
    private bool _hitThisTick;
    private int _cleanDrivingTicks;
    private int _lastChaseObstacle = -1;
    private bool _trackCleanDrivingThisTick;

    internal RaceParticipant(long id, string login, Racer racer, BotDriver? bot)
    {
        Id = id;
        Login = login;
        Racer = racer;
        Bot = bot;
        if (bot is null)
            racer.Collision += _ => _hitThisTick = true;
    }

    /// <summary>Id пользователя; у ботов — отрицательный.</summary>
    public long Id { get; }
    public string Login { get; }
    public Racer Racer { get; }
    public BotDriver? Bot { get; }
    public bool IsBot => Bot is not null;
    public int LongestCleanDrivingTicks { get; private set; }
    /// <summary>Номер последнего применённого ввода — клиент сверяет по нему своё предсказание.</summary>
    public int LastProcessedSeq { get; private set; }
    /// <summary>Игрок вышел из комнаты во время заезда — его машина больше не управляется.</summary>
    public bool Left { get; set; }
    internal float PreviousDistance { get; private set; }
    internal float PreviousCarX { get; private set; }

    /// <summary>Вводы с номерами firstSeq, firstSeq+1, … Уже полученные отбрасываются.</summary>
    public void AddInputs(int firstSeq, IReadOnlyList<byte> inputs)
    {
        for (var i = 0; i < inputs.Count; i++)
        {
            var seq = firstSeq + i;
            if (seq <= _lastReceivedSeq)
                continue;
            _lastReceivedSeq = seq;
            _inputs.Enqueue((seq, RaceInput.Unpack(inputs[i])));
        }

        while (_inputs.Count > MaxBufferedInputs)
            _inputs.Dequeue();
    }

    internal void Step(float time, WolfChase? chase, float paceLimit)
    {
        _trackCleanDrivingThisTick = !IsBot && !Left && !Racer.Finished;
        PreviousDistance = Racer.Distance;
        PreviousCarX = Racer.CarX;
        _hitThisTick = false;
        Racer.Step(NextInput(time, chase), time, paceLimit);
        if (!Left && !Racer.Finished && chase is not null)
            chase.HitObstacles(Racer, PreviousCarX, PreviousDistance, ref _lastChaseObstacle);
    }

    internal void RecordCleanDriving()
    {
        if (!_trackCleanDrivingThisTick)
            return;

        if (_hitThisTick || Racer.SkidTime > 0 || Racer.SpinTime > 0 || Racer.Distance <= PreviousDistance)
        {
            _cleanDrivingTicks = 0;
            return;
        }

        _cleanDrivingTicks++;
        LongestCleanDrivingTicks = Math.Max(LongestCleanDrivingTicks, _cleanDrivingTicks);
    }

    private RaceInput NextInput(float time, WolfChase? chase)
    {
        if (Bot is not null)
            return Racer.Finished ? RaceInput.None : chase?.BotInput(Racer) ?? Bot.Decide(Racer, time);
        if (Left)
            return RaceInput.None;
        if (_inputs.TryDequeue(out var next))
        {
            LastProcessedSeq = next.Seq;
            _lastInput = next.Input;
        }
        return _lastInput;
    }
}

/// <summary>
/// Заезд целиком: мир (из трассы и seed) и машины всех участников. Шаг — фиксированный тик
/// (<see cref="RaceRules.TickRate"/> в секунду). Сервер ведёт заезд этим классом и рассылает снапшоты;
/// время заезда, финиш и столкновения считаются только здесь.
/// </summary>
public sealed class RaceSimulation
{
    private readonly List<RaceParticipant> _participants = [];
    private readonly WolfChase? _chase;

    public RaceSimulation(TrackLayout layout, int seed)
    {
        World = new RaceWorld(layout, seed);
        if (layout.HasWolfChase)
            _chase = new WolfChase(layout, seed);
    }

    public RaceWorld World { get; }
    public IReadOnlyList<RaceParticipant> Participants => _participants;
    public WolfChaseState? Chase => _chase?.State;
    /// <summary>Сколько тиков прошло с начала заезда.</summary>
    public int Tick { get; private set; }
    public float Time => Tick * RaceRules.TickSeconds;

    /// <summary>Все игроки, оставшиеся в комнате, финишировали.</summary>
    public bool AllPlayersDone => _participants.Where(p => !p.IsBot && !p.Left).All(p => p.Racer.Finished);
    /// <summary>Бот доехал раньше игрока — игрок уже проиграл, ждать его не нужно.</summary>
    public bool BotFinished => _participants.Any(p => p.IsBot && p.Racer.Finished);
    public bool IsOver => Chase?.Caught == true || AllPlayersDone || BotFinished;

    public RaceParticipant AddPlayer(long userId, string login, CarStats stats)
    {
        var participant = new RaceParticipant(userId, login, NewRacer(stats), bot: null);
        _participants.Add(participant);
        return participant;
    }

    public RaceParticipant AddBot(long id, string login, CarStats stats)
    {
        var participant = new RaceParticipant(id, login, NewRacer(stats), new BotDriver());
        _participants.Add(participant);
        return participant;
    }

    public RaceParticipant? Find(long id) => _participants.Find(p => p.Id == id);

    private Racer NewRacer(CarStats stats)
    {
        var racer = new Racer(World, stats);
        if (_chase is not null)
            racer.SetStartingX(World.Layout.Lanes[_participants.Count % World.Layout.Lanes.Count].X);
        return racer;
    }

    /// <summary>Один тик: каждый участник получает свой ввод и делает шаг физики.</summary>
    public void Step()
    {
        if (Chase?.Caught == true)
            return;

        var time = Time;
        if (_chase is null || _chase.State.Hits >= World.Layout.WolfHitsToFinish)
        {
            foreach (var participant in _participants)
                participant.Step(time, null, float.PositiveInfinity);
        }
        else
        {
            StepChase(_chase, time);
        }
        foreach (var participant in _participants)
            participant.RecordCleanDriving();
        Tick++;
    }

    private void StepChase(WolfChase chase, float time)
    {
        var rear = _participants.Where(p => !p.Left).MinBy(p => p.Racer.Distance)?.Racer;
        var rearDistance = rear?.Distance ?? 0;
        var rearSpeed = rear?.Speed ?? 0;
        foreach (var participant in _participants)
            chase.Observe(participant);
        foreach (var participant in _participants)
        {
            var paceLimit = WolfChase.PaceLimit(participant.Racer.Distance, rearDistance, rearSpeed);
            participant.Step(time, chase, paceLimit);
        }
        chase.ResolveCarContact(_participants);
        rear = _participants.Where(p => !p.Left).MinBy(p => p.Racer.Distance)?.Racer;
        if (chase.Step(rear, _participants, time))
            foreach (var participant in _participants)
                if (!participant.Left)
                    participant.Racer.Finish();
    }
}
