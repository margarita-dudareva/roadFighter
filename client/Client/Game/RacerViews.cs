using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

/// <summary>Всё, что нужно, чтобы нарисовать машину и её половину экрана.</summary>
public interface IRacerView
{
    /// <summary>Сколько пикселей проехал игрок (от линии старта).</summary>
    float Distance { get; }
    /// <summary>X центра машины внутри своей половины экрана.</summary>
    float CarX { get; }
    float Speed { get; }
    float RaceTime { get; }
    RacerFlags Flags { get; }
    /// <summary>Положение препятствия для этой машины (пешеходы идут, когда она подъезжает).</summary>
    float ObstacleX(int index);
    /// <summary>Подобрала ли эта машина монету с данным номером (подобранную не рисуем).</summary>
    bool CoinTaken(int index);
    int CoinsCollected { get; }
    BolidePhase Bolide { get; }
    float BolideY { get; }
}

/// <summary>
/// Своя машина с предсказанием на клиенте. Каждый тик клиент сразу применяет свой ввод той же физикой, что и сервер
/// (<see cref="Racer"/> из Shared), — машина откликается без задержки на пинг. Когда приходит снапшот, машина
/// ставится в состояние сервера и заново проезжает ещё не подтверждённые сервером вводы. Если предсказание
/// разошлось с сервером, разница гасится плавно, чтобы машина не прыгала.
/// </summary>
public sealed class PredictedRacer : IRacerView
{
    /// <summary>Сколько неподтверждённых вводов храним (4 с) — больше не понадобится даже при плохой связи.</summary>
    private const int MaxHistory = 120;
    /// <summary>Расхождение больше — не сглаживаем, а сразу ставим (например, после удара, которого клиент не предсказал).</summary>
    private const float SnapDistance = 150f;
    private const float ErrorDecay = 10f;

    private readonly Racer _racer;
    private readonly List<(int Seq, RaceInput Input, float Time)> _history = new();
    private float _errorDistance;
    private float _errorX;
    private float _previousDistance;
    private float _previousX;
    private float _alpha = 1;

    public PredictedRacer(RaceWorld world, CarStats stats)
    {
        _racer = new Racer(world, stats);
        _previousDistance = _racer.Distance;
        _previousX = _racer.CarX;
    }

    /// <summary>Номер последнего отправленного ввода.</summary>
    public int Seq { get; private set; }
    public Racer Racer => _racer;

    // Для отрисовки: между тиками — плавно от прошлого положения к текущему, плюс гаснущая ошибка предсказания
    public float Distance => Lerp(_previousDistance, _racer.Distance) + _errorDistance;
    public float CarX => Lerp(_previousX, _racer.CarX) + _errorX;
    public float Speed => _racer.Speed;
    public float RaceTime => _racer.RaceTime;
    public RacerFlags Flags => _racer.Flags;
    public float ObstacleX(int index) => _racer.ObstacleX(index);
    public bool CoinTaken(int index) => _racer.CoinTaken(index);
    public int CoinsCollected => _racer.CoinsCollected;
    public BolidePhase Bolide => _racer.Bolide;
    public float BolideY => _racer.BolideY;

    /// <summary>Доля пройденного времени до следующего тика (0..1) — для плавной отрисовки.</summary>
    public void SetFrameAlpha(float alpha) => _alpha = Math.Clamp(alpha, 0, 1);

    /// <summary>Один тик: применяет ввод и запоминает его до подтверждения сервером. Возвращает номер ввода.</summary>
    public int Step(RaceInput input, float time)
    {
        _previousDistance = _racer.Distance;
        _previousX = _racer.CarX;
        _racer.Step(input, time);

        var decay = MathF.Exp(-ErrorDecay * RaceRules.TickSeconds);
        _errorDistance *= decay;
        _errorX *= decay;

        _history.Add((++Seq, input, time));
        if (_history.Count > MaxHistory)
            _history.RemoveAt(0);
        return Seq;
    }

    /// <summary>Последние <paramref name="count"/> вводов — их и шлём серверу (повтор спасает от потерь пакетов).</summary>
    public (int FirstSeq, byte[] Inputs) RecentInputs(int count)
    {
        var take = Math.Min(count, _history.Count);
        var inputs = new byte[take];
        for (var i = 0; i < take; i++)
            inputs[i] = _history[_history.Count - take + i].Input.Pack();
        return (Seq - take + 1, inputs);
    }

    /// <summary>Сверка с сервером: его состояние + повтор неподтверждённых вводов.</summary>
    public void Reconcile(RacerSnapshotEntry server)
    {
        var shownDistance = _racer.Distance + _errorDistance;
        var shownX = _racer.CarX + _errorX;

        _racer.Restore(server.State);
        _history.RemoveAll(h => h.Seq <= server.LastInputSeq);
        foreach (var (_, input, time) in _history)
            _racer.Step(input, time);

        _errorDistance = shownDistance - _racer.Distance;
        _errorX = shownX - _racer.CarX;
        if (Math.Abs(_errorDistance) > SnapDistance)
            _errorDistance = _errorX = 0;
        _previousDistance = _racer.Distance;
        _previousX = _racer.CarX;
    }

    private float Lerp(float from, float to) => from + (to - from) * _alpha;
}

/// <summary>
/// Машина соперника (или бота) по снапшотам сервера. Снапшоты приходят 30 раз в секунду; между ними машина едет сама
/// по последней скорости, а к присланной позиции подтягивается плавно — без рывков.
/// </summary>
public sealed class RemoteRacer : IRacerView
{
    private const float SnapDistance = 200f;
    private const float Smoothing = 12f;

    private float _targetDistance;
    private float _targetX;
    private RacerState? _state;

    public RemoteRacer(RaceWorld world, float? startingX = null)
    {
        Distance = _targetDistance = RaceRules.StartDistance;
        CarX = _targetX = startingX ?? world.Layout.PlayerStartX;
        StartX = world.Obstacles.Select(o => (float)o.Placement.StartX).ToArray();
        _world = world;
    }

    private readonly RaceWorld _world;

    public float Distance { get; private set; }
    public float CarX { get; private set; }
    public float Speed => _state?.Speed ?? 0;
    public float RaceTime => _state?.RaceTime ?? 0;
    public RacerFlags Flags => _state?.Flags ?? RacerFlags.None;
    private float[] StartX { get; }
    public float ObstacleX(int index) =>
        _state is { } s && index < s.ObstacleX.Length ? s.ObstacleX[index] : StartX[index];
    public bool CoinTaken(int index) => _state is { } s && index < s.CoinTaken.Length && s.CoinTaken[index];
    public int CoinsCollected => _state?.CoinsCollected(_world) ?? 0;
    public BolidePhase Bolide => _state?.Bolide ?? BolidePhase.Waiting;
    public float BolideY => _state?.BolideY ?? 0;

    public void Apply(RacerState state, bool snap = false)
    {
        if (snap || _state is null || Math.Abs(state.Distance - Distance) > SnapDistance)
        {
            Distance = state.Distance;
            CarX = state.CarX;
        }
        _targetDistance = state.Distance;
        _targetX = state.CarX;
        _state = state;
    }

    public void Update(float dt)
    {
        _targetDistance += Speed * dt;
        var k = 1 - MathF.Exp(-Smoothing * dt);
        Distance += (_targetDistance - Distance) * k;
        CarX += (_targetX - CarX) * k;
    }
}
