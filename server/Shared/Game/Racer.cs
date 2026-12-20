using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Game;

/// <summary>Болид машины: ещё не появился, едет по трассе, уехал, пойман этой машиной.</summary>
public enum BolidePhase : byte { Waiting = 0, Racing = 1, Gone = 2, Caught = 3 }

/// <summary>Что сейчас происходит с машиной — по этим флагам её рисуют.</summary>
[Flags]
public enum RacerFlags : byte
{
    None = 0,
    /// <summary>Машину крутит после столкновения.</summary>
    Spinning = 1,
    /// <summary>Машину заносит на грязи.</summary>
    Skidding = 2,
    /// <summary>Неуязвимость после удара (машина мигает).</summary>
    Blinking = 4,
    Finished = 8,
}

/// <summary>
/// Машина одного игрока в заезде: управление и физика. Только логика, без отрисовки. Шаг — фиксированный
/// (<see cref="RaceRules.TickSeconds"/>), поэтому сервер и клиент с одинаковым вводом получают одинаковый результат.
/// <para>
/// Столкновения (как в Road Fighter): удар носом или в корму — машину закручивает, отбрасывает вбок и резко
/// тормозит; касание боком — короткий занос и отброс в сторону. После удара машина полторы секунды мигает
/// и неуязвима. Грязь — занос в сторону: руль слушается хуже, скорость падает. Авария и пешеход снижают
/// скорость вдвое и ограничивают разгон на три секунды. Удар о лесовоз закручивает машину и тормозит её.
/// </para>
/// </summary>
public sealed class Racer
{
    private const float Dt = RaceRules.TickSeconds;

    public const float BrakeDeceleration = 320f;

    // Передачи: низкая — разгон в 1,7 раза быстрее, но не выше 55 % максимальной скорости. Включили низкую
    // на большой скорости — машина плавно сбрасывает до её потолка (торможение двигателем).
    public const float LowGearMaxSpeedFactor = 0.55f;
    public const float LowGearAccelerationFactor = 1.7f;
    public const float EngineBrakeDeceleration = 160f;
    public const float CoastDeceleration = 50f;
    /// <summary>Торможение после финиша: от максимальной скорости машина проедет ещё около 200 пикселей.</summary>
    public const float FinishBrakeDeceleration = 320f;

    // Препятствие
    public const float SlowdownSpeedFactor = 0.5f;
    public const float SlowdownDuration = 3f;

    // Удар о машину потока
    public const float SpinDuration = 0.8f;
    public const float SideSpinDuration = 0.35f;
    public const float SpinDeceleration = 200f;
    public const float FrontKick = 110f;
    public const float SideKick = 140f;
    public const float SideHitSpeedFactor = 0.8f;
    public const float RearEndSpeedFactor = 0.5f;
    public const float HeadOnSpeedFactor = 0.15f;
    public const float BlinkDuration = 1.5f;
    public const float LateralDamping = 5f;

    // Бордюр
    public const float EdgeHitMinVelocity = 40f;
    public const float EdgeBounce = 0.3f;
    public const float EdgeSpeedFactor = 0.85f;

    // Грязь
    public const float SkidDuration = 0.7f;
    public const float SkidDrift = 80f;
    public const float SkidSteerFactor = 0.35f;
    public const float SkidSpeedFactor = 0.8f;
    public const float SkidMaxSpeedFactor = 0.6f;
    public const int MudInset = 4;

    private readonly RaceWorld _world;
    private readonly List<TrafficCar> _cars = [];
    private readonly List<MudPatch> _mud = [];
    private readonly float[] _obstacleX;
    private readonly bool[] _obstacleHit;
    private readonly bool[] _coinTaken;
    private float _velX;
    private float _slowdownRemaining;
    private int _skidDir;
    private int _lastMudId;
    private float _bolideY;

    public Racer(RaceWorld world, CarStats stats)
    {
        _world = world;
        Stats = stats;
        _obstacleX = new float[world.Obstacles.Count];
        _obstacleHit = new bool[world.Obstacles.Count];
        _coinTaken = new bool[world.Coins.Count];
        Reset();
    }

    public RaceWorld World => _world;
    public event Action<RaceCollisionKind>? Collision;
    public CarStats Stats { get; }
    public float Distance { get; private set; }
    public float Speed { get; private set; }
    /// <summary>X центра машины внутри своей половины экрана.</summary>
    public float CarX { get; private set; }
    public bool Finished { get; private set; }
    /// <summary>Время заезда в секундах (по тикам симуляции); после финиша не меняется.</summary>
    public float RaceTime { get; private set; }
    /// <summary>Удары о машины потока.</summary>
    public int Hits { get; private set; }
    /// <summary>Заносы на грязи.</summary>
    public int Skids { get; private set; }
    /// <summary>Подобранные монеты (каждая машина собирает свои), ещё без штрафа.</summary>
    public int CoinsPicked { get; private set; }
    /// <summary>Монеты, потерянные при столкновениях с пешеходами, козами, досками (<see cref="ObstacleDefinition.CoinPenalty"/>).</summary>
    public int CoinsLost => CoinsLostFor(_world, _obstacleHit);
    /// <summary>Монеты, которые машина везёт: подобранные минус штраф (не меньше нуля). Они и идут на счёт.</summary>
    public int CoinsCollected => Math.Max(0, CoinsPicked - CoinsLost);
    /// <summary>Болид этой машины: появляется один раз за заезд, касание — приз.</summary>
    public BolidePhase Bolide { get; private set; }
    /// <summary>Мировая Y нижнего края болида (пока он едет).</summary>
    public float BolideY => _bolideY;
    public bool BolideCaught => Bolide == BolidePhase.Caught;
    public float SpinTime { get; private set; }
    public float SkidTime { get; private set; }
    public float BlinkTime { get; private set; }
    public int Score
    {
        get
        {
            var score = RaceRules.ScoreFor(RaceTime);
            // Столкновения уже хранятся в состоянии заезда и восстанавливаются из снапшота.
            for (var i = 0; i < _obstacleHit.Length; i++)
            {
                if (_obstacleHit[i])
                    score -= _world.Layout.Obstacles[_world.Obstacles[i].Kind].ScorePenalty;
            }

            return Math.Max(RaceRules.MinRaceScore, score);
        }
    }

    public RacerFlags Flags => FlagsOf(SpinTime, SkidTime, BlinkTime, Finished);

    public float CarBottom => RaceRules.CarBottom(Distance);

    /// <summary>Положение препятствия <paramref name="index"/> для этой машины: пешеходы идут, когда она подъезжает.</summary>
    public float ObstacleX(int index) => _obstacleX[index];

    /// <summary>Подобрала ли эта машина монету <paramref name="index"/> из <see cref="RaceWorld.Coins"/>.</summary>
    public bool CoinTaken(int index) => _coinTaken[index];

    public void Reset()
    {
        Distance = RaceRules.StartDistance;
        Speed = 0;
        CarX = _world.Layout.PlayerStartX;
        Finished = false;
        RaceTime = 0;
        Hits = Skids = CoinsPicked = 0;
        Array.Clear(_coinTaken);
        Bolide = BolidePhase.Waiting;
        _bolideY = 0;
        SpinTime = SkidTime = BlinkTime = 0;
        _velX = 0;
        _slowdownRemaining = 0;
        _skidDir = 0;
        _lastMudId = -1;
        for (var i = 0; i < _obstacleX.Length; i++)
        {
            _obstacleX[i] = _world.Obstacles[i].Placement.StartX;
            _obstacleHit[i] = false;
        }
    }

    /// <summary>Один тик физики.</summary>
    /// <param name="time">Время от старта заезда — по нему стоят машины потока (у всех одинаково).</param>
    public void Step(RaceInput input, float time) => Step(input, time, float.PositiveInfinity);

    internal void Step(RaceInput input, float time, float paceLimit)
    {
        SpinTime = Math.Max(0, SpinTime - Dt);
        SkidTime = Math.Max(0, SkidTime - Dt);
        BlinkTime = Math.Max(0, BlinkTime - Dt);

        if (Finished)
        {
            // После финиша управление отключено: машина катится и плавно тормозит до остановки.
            Speed = Math.Max(0, Speed - FinishBrakeDeceleration * Dt);
            MoveSideways(0);
            Distance += Speed * Dt;
            return;
        }

        RaceTime += Dt;
        var previousSpeed = Speed;
        var spinning = SpinTime > 0;
        var skidding = SkidTime > 0;
        var throttle = input.Throttle && !spinning;
        var acceleration = Stats.Acceleration * (input.LowGear ? LowGearAccelerationFactor : 1f);

        var slowdownTime = Math.Min(Dt, _slowdownRemaining);
        if (throttle)
        {
            if (slowdownTime > 0)
                Speed = Math.Min(Speed + acceleration * slowdownTime, Stats.MaxSpeed * SlowdownSpeedFactor);
            Speed += acceleration * (Dt - slowdownTime);
        }
        else
        {
            Speed -= (input.Brake ? BrakeDeceleration : CoastDeceleration) * Dt;
        }
        if (spinning) Speed -= SpinDeceleration * Dt;
        if (skidding && Speed > Stats.MaxSpeed * SkidMaxSpeedFactor)
            Speed = Math.Max(Stats.MaxSpeed * SkidMaxSpeedFactor, Speed - BrakeDeceleration * Dt);
        Speed = Math.Clamp(Speed, 0, Stats.MaxSpeed);
        if (input.LowGear)
        {
            var lowGearMax = Stats.MaxSpeed * LowGearMaxSpeedFactor;
            Speed = previousSpeed > lowGearMax
                ? Math.Min(Speed, Math.Max(lowGearMax, previousSpeed - EngineBrakeDeceleration * Dt))
                : Math.Min(Speed, lowGearMax);
        }
        Speed = Math.Min(Speed, Math.Max(paceLimit, previousSpeed - BrakeDeceleration * Dt));
        _slowdownRemaining -= slowdownTime;

        var previousX = CarX;
        var previousDistance = Distance;
        // рулить можно только в движении; пока крутит — руль не работает, на грязи — работает хуже и сносит
        var steer = 0f;
        if (Speed > 0 && !spinning)
            steer = input.Steer * Stats.SteerSpeed * (skidding ? SkidSteerFactor : 1f);
        if (Speed > 0 && skidding)
            steer += _skidDir * SkidDrift;
        MoveSideways(steer);

        Distance += Speed * Dt;

        HitObstacles(previousX, previousDistance);
        HitTraffic(time);
        HitMud();
        PickCoins(previousDistance);
        MoveBolide();

        if (!_world.Layout.HasWolfChase && Distance >= _world.Layout.FinishDistance)
            Finish();
    }

    internal void Finish() => Finished = true;

    /// <summary>Сколько монет потеряно на препятствиях со штрафом — по отметкам столкновений (они есть и в снапшоте).</summary>
    public static int CoinsLostFor(RaceWorld world, IReadOnlyList<bool> obstacleHit)
    {
        var lost = 0;
        for (var i = 0; i < obstacleHit.Count && i < world.Obstacles.Count; i++)
        {
            if (obstacleHit[i])
                lost += world.Layout.Obstacles[world.Obstacles[i].Kind].CoinPenalty;
        }

        return lost;
    }

    internal void SetStartingX(int x) => CarX = x;

    internal static RacerFlags FlagsOf(float spinTime, float skidTime, float blinkTime, bool finished) =>
        (spinTime > 0 ? RacerFlags.Spinning : 0)
        | (skidTime > 0 ? RacerFlags.Skidding : 0)
        | (blinkTime > 0 ? RacerFlags.Blinking : 0)
        | (finished ? RacerFlags.Finished : 0);

    public RacerState Capture() => new(
        Distance, Speed, CarX, _velX, RaceTime, SpinTime, SkidTime, BlinkTime, _slowdownRemaining,
        (sbyte)_skidDir, _lastMudId, Hits, Skids, Finished,
        (float[])_obstacleX.Clone(), (bool[])_obstacleHit.Clone(), (bool[])_coinTaken.Clone(), Bolide, _bolideY);

    /// <summary>Ставит машину в присланное сервером состояние (для сверки предсказания).</summary>
    public void Restore(RacerState s)
    {
        Distance = s.Distance;
        Speed = s.Speed;
        CarX = s.CarX;
        _velX = s.VelX;
        RaceTime = s.RaceTime;
        SpinTime = s.SpinTime;
        SkidTime = s.SkidTime;
        BlinkTime = s.BlinkTime;
        _slowdownRemaining = s.SlowdownRemaining;
        _skidDir = s.SkidDir;
        _lastMudId = s.LastMudId;
        Hits = s.Hits;
        Skids = s.Skids;
        Finished = s.Finished;
        for (var i = 0; i < _obstacleX.Length && i < s.ObstacleX.Length; i++)
        {
            _obstacleX[i] = s.ObstacleX[i];
            _obstacleHit[i] = s.ObstacleHit[i];
        }

        Bolide = s.Bolide;
        _bolideY = s.BolideY;
        CoinsPicked = 0;
        for (var i = 0; i < _coinTaken.Length; i++)
        {
            _coinTaken[i] = i < s.CoinTaken.Length && s.CoinTaken[i];
            if (_coinTaken[i])
                CoinsPicked++;
        }
    }

    /// <summary>Боковое движение: руль + затухающий отброс. Отброшенная в бордюр машина отскакивает и теряет скорость.</summary>
    private void MoveSideways(float steer)
    {
        CarX += (steer + _velX) * Dt;
        _velX *= MathF.Exp(-LateralDamping * Dt);

        var half = RaceRules.CarWidth / 2f;
        float min = _world.Layout.RoadLeft + half, max = _world.Layout.RoadRight - half;
        if (CarX >= min && CarX <= max)
            return;

        var outward = CarX < min ? -1 : 1;
        CarX = Math.Clamp(CarX, min, max);
        if (_velX * outward > EdgeHitMinVelocity)
        {
            _velX = -_velX * EdgeBounce;
            Speed *= EdgeSpeedFactor;
        }
        else if (_velX * outward > 0)
        {
            _velX = 0;
        }
    }

    private void HitObstacles(float previousX, float previousDistance)
    {
        for (var i = 0; i < _obstacleX.Length; i++)
        {
            var obstacle = _world.Obstacles[i];
            var previousObstacleX = _obstacleX[i];
            var obstacleX = _obstacleX[i] = obstacle.AdvanceX(previousObstacleX, previousDistance, Distance, Dt);

            if (_obstacleHit[i] || obstacle.IsWaitingToLaunch(obstacleX) || obstacle.IsGone(previousObstacleX)
                || (Speed == 0 && obstacleX == previousObstacleX)
                || !obstacle.IntersectsCar(previousX, previousDistance, CarX, Distance, previousObstacleX, obstacleX))
                continue;

            _obstacleHit[i] = TryHitObstacle(obstacle, obstacleX, i);
        }
    }

    internal bool TryHitObstacle(RaceObstacle obstacle, float obstacleX, int index)
    {
        var definition = _world.Layout.Obstacles[obstacle.Kind];
        if (definition.SpinsCar)
        {
            if (BlinkTime > 0)
                return false;

            Speed *= RearEndSpeedFactor;
            StartCollisionSpin(CollisionSide(obstacleX, index) * FrontKick, SpinDuration);
        }
        else if (definition.IsSlippery)
        {
            StartSkid(obstacleX);
        }
        else
        {
            Speed *= SlowdownSpeedFactor;
            _slowdownRemaining = SlowdownDuration;
        }

        var kind = obstacle.Placement.EndX.HasValue ? RaceCollisionKind.MovingObstacle : RaceCollisionKind.RoadObstacle;
        Collision?.Invoke(kind);
        return true;
    }

    private void HitTraffic(float time)
    {
        if (BlinkTime > 0)
            return; // после удара машина неуязвима, пока мигает

        const float inset = RaceRules.HitboxInset;
        float left = CarX - RaceRules.CarWidth / 2f + inset, right = CarX + RaceRules.CarWidth / 2f - inset;
        float bottom = CarBottom + inset, top = CarBottom + RaceRules.CarHeight - inset;

        _world.Traffic.Collect(_cars, bottom, top, time);
        foreach (var car in _cars)
        {
            var overlapX = Math.Min(right, car.X + car.Width / 2f - inset) - Math.Max(left, car.X - car.Width / 2f + inset);
            var overlapY = Math.Min(top, car.WorldY + car.Height - inset) - Math.Max(bottom, car.WorldY + inset);
            if (overlapX <= 0 || overlapY <= 0)
                continue;

            HitCar(car, overlapX, overlapY);
            return;
        }
    }

    private void HitCar(TrafficCar car, float overlapX, float overlapY)
    {
        var side = CollisionSide(car.X, car.Id);

        if (overlapX < overlapY)
        {
            // задели боком: расталкиваемся, короткий занос
            CarX += side * overlapX;
            Speed *= SideHitSpeedFactor;
            StartCollisionSpin(side * SideKick, Math.Max(SpinTime, SideSpinDuration));
        }
        else
        {
            var weAreAhead = CarBottom + RaceRules.CarHeight / 2f > car.WorldY + car.Height / 2f;
            if (weAreAhead)
            {
                // попутная въехала в нас сзади (мы стояли или ползли): толкает вперёд
                Distance += overlapY;
                Speed = Math.Max(Speed, car.Speed);
            }
            else
            {
                // въехали сами: откатываемся за машину, чтобы не застрять в ней
                Distance -= overlapY;
                Speed = car.Oncoming ? Speed * HeadOnSpeedFactor : Math.Min(Speed, car.Speed) * RearEndSpeedFactor;
            }
            StartCollisionSpin(side * FrontKick, SpinDuration);
        }

        Hits++;
        Collision?.Invoke(RaceCollisionKind.Traffic);
    }

    internal void HitRacer(int side, float lateralSeparation = 0, float rearSeparation = 0)
    {
        if (lateralSeparation > 0)
        {
            var halfWidth = RaceRules.CarWidth / 2f;
            CarX = Math.Clamp(CarX + side * lateralSeparation, _world.Layout.RoadLeft + halfWidth, _world.Layout.RoadRight - halfWidth);
            Speed *= SideHitSpeedFactor;
            StartCollisionSpin(side * SideKick, SideSpinDuration);
        }
        else
        {
            Distance = Math.Max(RaceRules.StartDistance, Distance - rearSeparation);
            Speed *= RearEndSpeedFactor;
            StartCollisionSpin(side * FrontKick, SpinDuration);
        }
        Collision?.Invoke(RaceCollisionKind.Racer);
    }

    // Если удар пришёлся ровно по центру, направление отброса определяется по чётности id.
    private int CollisionSide(float x, int id) =>
        Math.Abs(CarX - x) > 0.5f ? Math.Sign(CarX - x) : (id % 2 == 0 ? 1 : -1);

    private void StartCollisionSpin(float lateralVelocity, float duration)
    {
        _velX = lateralVelocity;
        SpinTime = duration;
        BlinkTime = BlinkDuration;
    }

    private void HitMud()
    {
        float left = CarX - RaceRules.CarWidth / 2f, right = CarX + RaceRules.CarWidth / 2f;
        float bottom = CarBottom, top = CarBottom + RaceRules.CarHeight;

        _world.Mud.Collect(_mud, bottom, top);
        foreach (var mud in _mud)
        {
            if (right <= mud.X + MudInset || left >= mud.X + mud.Width - MudInset
                || top <= mud.WorldY + MudInset || bottom >= mud.WorldY + mud.Height - MudInset)
                continue;
            if (mud.Id == _lastMudId)
                return; // всё ещё в той же луже — занос уже был

            _lastMudId = mud.Id;
            StartSkid(mud.X + mud.Width / 2f);
            Collision?.Invoke(RaceCollisionKind.RoadObstacle);
            return;
        }
    }

    /// <summary>
    /// Подбор монет: машина берёт монету, если её корпус прошёл по монете за этот тик (с учётом пути за тик —
    /// на большой скорости машина проезжает больше, чем высота монеты).
    /// </summary>
    private void PickCoins(float previousDistance)
    {
        var coins = _world.Coins;
        if (coins.Count == 0)
            return;

        float left = CarX - RaceRules.CarWidth / 2f, right = CarX + RaceRules.CarWidth / 2f;
        var bottom = RaceRules.CarBottom(Math.Min(previousDistance, Distance));
        var top = CarBottom + RaceRules.CarHeight;
        for (var i = FirstCoinAbove(bottom - RaceRules.CoinSize); i < coins.Count && coins[i].WorldY <= top; i++)
        {
            var coin = coins[i];
            if (_coinTaken[i] || coin.X + RaceRules.CoinSize / 2f <= left || coin.X - RaceRules.CoinSize / 2f >= right)
                continue;

            _coinTaken[i] = true;
            CoinsPicked++;
        }
    }

    /// <summary>
    /// Болид появляется сзади, чуть ниже нижнего края экрана (<see cref="RaceRules.BolideSpawnBehind"/>), когда
    /// время заезда машины доходит до <see cref="RaceWorld.BolideSpawnTime"/>, и едет вверх быстрее любой машины.
    /// Коснулась его машина — приз; болид обогнал и ушёл за верх экрана — больше не появится.
    /// </summary>
    private void MoveBolide()
    {
        if (Bolide == BolidePhase.Waiting && RaceTime >= _world.BolideSpawnTime)
        {
            Bolide = BolidePhase.Racing;
            _bolideY = Distance - RaceRules.BolideHeight - RaceRules.BolideSpawnBehind;
        }

        if (Bolide != BolidePhase.Racing)
            return;

        _bolideY += RaceRules.BolideSpeed * Dt;
        if (_bolideY > Distance + RaceRules.ScreenHeight + RaceRules.BolideHeight)
        {
            Bolide = BolidePhase.Gone;
            return;
        }

        const float inset = RaceRules.HitboxInset;
        var overlapX = Math.Abs(CarX - _world.BolideX) < (RaceRules.CarWidth + RaceRules.BolideWidth) / 2f - inset;
        var overlapY = _bolideY < CarBottom + RaceRules.CarHeight - inset && CarBottom + inset < _bolideY + RaceRules.BolideHeight;
        if (overlapX && overlapY)
            Bolide = BolidePhase.Caught;
    }

    /// <summary>Индекс первой монеты с WorldY не ниже <paramref name="worldY"/> (монеты отсортированы по WorldY).</summary>
    private int FirstCoinAbove(float worldY)
    {
        var coins = _world.Coins;
        int lo = 0, hi = coins.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (coins[mid].WorldY < worldY) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private void StartSkid(float centerX)
    {
        _skidDir = CarX >= centerX ? 1 : -1;
        SkidTime = SkidDuration;
        Speed *= SkidSpeedFactor;
        Skids++;
    }
}

/// <summary>Полное состояние машины — сервер присылает его в снапшотах, клиент по нему сверяет своё предсказание.</summary>
public sealed record RacerState(
    float Distance, float Speed, float CarX, float VelX, float RaceTime,
    float SpinTime, float SkidTime, float BlinkTime, float SlowdownRemaining,
    sbyte SkidDir, int LastMudId, int Hits, int Skids, bool Finished,
    float[] ObstacleX, bool[] ObstacleHit, bool[] CoinTaken, BolidePhase Bolide = BolidePhase.Waiting, float BolideY = 0)
{
    /// <summary>Подобранные монеты без штрафа.</summary>
    public int CoinsPicked => CoinTaken.Count(taken => taken);

    /// <summary>Монеты, которые машина везёт: подобранные минус штраф за столкновения (как <see cref="Racer.CoinsCollected"/>).</summary>
    public int CoinsCollected(RaceWorld world) => Math.Max(0, CoinsPicked - Racer.CoinsLostFor(world, ObstacleHit));

    public RacerFlags Flags => Racer.FlagsOf(SpinTime, SkidTime, BlinkTime, Finished);

    public void Write(PayloadWriter writer)
    {
        foreach (var value in new[] { Distance, Speed, CarX, VelX, RaceTime, SpinTime, SkidTime, BlinkTime, SlowdownRemaining })
            writer.WriteSingle(value);
        writer.WriteByte((byte)SkidDir);
        writer.WriteInt32(LastMudId);
        writer.WriteUInt16((ushort)Math.Clamp(Hits, 0, ushort.MaxValue));
        writer.WriteUInt16((ushort)Math.Clamp(Skids, 0, ushort.MaxValue));
        writer.WriteBool(Finished);
        writer.WriteByte((byte)ObstacleX.Length);
        for (var i = 0; i < ObstacleX.Length; i++)
        {
            writer.WriteSingle(ObstacleX[i]);
            writer.WriteBool(ObstacleHit[i]);
        }

        // взятые монеты — битами: uint16 количество монет, затем ceil(n/8) байт, младший бит — монета с меньшим номером
        writer.WriteUInt16((ushort)CoinTaken.Length);
        for (var i = 0; i < CoinTaken.Length; i += 8)
        {
            byte bits = 0;
            for (var bit = 0; bit < 8 && i + bit < CoinTaken.Length; bit++)
                if (CoinTaken[i + bit])
                    bits |= (byte)(1 << bit);
            writer.WriteByte(bits);
        }

        writer.WriteByte((byte)Bolide);
        writer.WriteSingle(BolideY);
    }

    public static RacerState Read(ref PayloadReader reader)
    {
        var floats = new float[9];
        for (var i = 0; i < floats.Length; i++)
            floats[i] = reader.ReadSingle();
        var skidDir = (sbyte)reader.ReadByte();
        var lastMud = reader.ReadInt32();
        var hits = reader.ReadUInt16();
        var skids = reader.ReadUInt16();
        var finished = reader.ReadBool();
        var count = reader.ReadByte();
        var obstacleX = new float[count];
        var obstacleHit = new bool[count];
        for (var i = 0; i < count; i++)
        {
            obstacleX[i] = reader.ReadSingle();
            obstacleHit[i] = reader.ReadBool();
        }

        var coins = new bool[reader.ReadUInt16()];
        for (var i = 0; i < coins.Length; i += 8)
        {
            var bits = reader.ReadByte();
            for (var bit = 0; bit < 8 && i + bit < coins.Length; bit++)
                coins[i + bit] = (bits & (1 << bit)) != 0;
        }

        var bolide = (BolidePhase)reader.ReadByte();
        var bolideY = reader.ReadSingle();

        return new RacerState(
            floats[0], floats[1], floats[2], floats[3], floats[4], floats[5], floats[6], floats[7], floats[8],
            skidDir, lastMud, hits, skids, finished, obstacleX, obstacleHit, coins, bolide, bolideY);
    }
}
