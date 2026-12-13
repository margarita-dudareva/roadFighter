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

    internal void Step(float time)
    {
        var trackCleanDriving = !IsBot && !Left && !Racer.Finished;
        var previousDistance = Racer.Distance;
        _hitThisTick = false;
        Racer.Step(NextInput(time), time);

        if (!trackCleanDriving)
            return;

        if (_hitThisTick || Racer.SkidTime > 0 || Racer.SpinTime > 0 || Racer.Distance <= previousDistance)
        {
            _cleanDrivingTicks = 0;
            return;
        }

        _cleanDrivingTicks++;
        LongestCleanDrivingTicks = Math.Max(LongestCleanDrivingTicks, _cleanDrivingTicks);
    }

    private RaceInput NextInput(float time)
    {
        if (Bot is not null)
            return Bot.Decide(Racer, time);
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
    private readonly List<RaceParticipant> _participants = new();

    public RaceSimulation(TrackLayout layout, int seed)
    {
        World = new RaceWorld(layout, seed);
    }

    public RaceWorld World { get; }
    public IReadOnlyList<RaceParticipant> Participants => _participants;
    /// <summary>Сколько тиков прошло с начала заезда.</summary>
    public int Tick { get; private set; }
    public float Time => Tick * RaceRules.TickSeconds;

    /// <summary>Все игроки, оставшиеся в комнате, финишировали.</summary>
    public bool AllPlayersDone => _participants.Where(p => !p.IsBot && !p.Left).All(p => p.Racer.Finished);

    public RaceParticipant AddPlayer(long userId, string login, CarStats stats)
    {
        var participant = new RaceParticipant(userId, login, new Racer(World, stats), bot: null);
        _participants.Add(participant);
        return participant;
    }

    public RaceParticipant AddBot(long id, string login, CarStats stats)
    {
        var participant = new RaceParticipant(id, login, new Racer(World, stats), new BotDriver());
        _participants.Add(participant);
        return participant;
    }

    public RaceParticipant? Find(long id) => _participants.Find(p => p.Id == id);

    /// <summary>Один тик: каждый участник получает свой ввод и делает шаг физики.</summary>
    public void Step()
    {
        var time = Time;
        foreach (var participant in _participants)
            participant.Step(time);
        Tick++;
    }
}
