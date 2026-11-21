using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

/// <summary>Ввод игрока за один кадр: газ, тормоз, руль (-1 влево, 0, +1 вправо).</summary>
public readonly record struct RaceInput(bool Throttle, bool Brake, int Steer);

/// <summary>Всё, что нужно, чтобы нарисовать машину: свою (PlayerRace) или соперника (RemoteRacer).</summary>
public interface IRacerView
{
    /// <summary>Сколько пикселей проехал игрок (от линии старта).</summary>
    float Distance { get; }
    /// <summary>X центра машины внутри своей половины экрана.</summary>
    float CarX { get; }
    float Speed { get; }
    RacerFlags Flags { get; }
}

/// <summary>
/// Заезд одного игрока: управление и физика своей машины. Только логика, без отрисовки.
/// Все скорости — пиксели виртуального экрана в секунду.
/// <para>
/// Столкновения (как в Road Fighter): удар носом или в корму — машину закручивает, отбрасывает вбок и резко
/// тормозит; касание боком — короткий занос и отброс в сторону. После удара машина полторы секунды мигает
/// и неуязвима. Грязь — занос в сторону: руль слушается хуже, скорость падает.
/// </para>
/// </summary>
public sealed class PlayerRace : IRacerView
{
    public const float MaxSpeed = 360f;
    public const float Acceleration = 140f;
    public const float BrakeDeceleration = 320f;
    public const float CoastDeceleration = 50f;
    public const float SteerSpeed = 110f;
    /// <summary>Торможение после финиша: от максимальной скорости машина проедет ещё около 200 пикселей.</summary>
    public const float FinishBrakeDeceleration = 320f;

    private const float SlowdownSpeedFactor = 0.5f;
    private const float SlowdownDuration = 3f;

    // Удар о машину потока
    /// <summary>Удар носом или в корму: столько секунд машину крутит, руль и газ не работают.</summary>
    public const float SpinDuration = 0.8f;
    /// <summary>Касание боком: короткий занос.</summary>
    public const float SideSpinDuration = 0.35f;
    /// <summary>Дополнительное торможение, пока машину крутит.</summary>
    public const float SpinDeceleration = 200f;
    /// <summary>Боковой отброс после удара носом, px/с (затухает).</summary>
    public const float FrontKick = 110f;
    /// <summary>Боковой отброс при касании боком, px/с — сильнее: машины расталкивают друг друга.</summary>
    public const float SideKick = 140f;
    public const float SideHitSpeedFactor = 0.8f;
    /// <summary>Догнали попутную: скорость = min(своя, её) × это.</summary>
    public const float RearEndSpeedFactor = 0.5f;
    /// <summary>Лоб в лоб со встречной: от скорости остаётся эта доля.</summary>
    public const float HeadOnSpeedFactor = 0.15f;
    /// <summary>Неуязвимость после удара (машина мигает), с.</summary>
    public const float BlinkDuration = 1.5f;
    /// <summary>Затухание бокового отброса, 1/с.</summary>
    public const float LateralDamping = 5f;

    // Бордюр: отброшенная машина отскакивает от края асфальта и теряет скорость
    public const float EdgeHitMinVelocity = 40f;
    public const float EdgeBounce = 0.3f;
    public const float EdgeSpeedFactor = 0.85f;

    // Грязь
    public const float SkidDuration = 0.7f;
    /// <summary>Снос в сторону на грязи, px/с.</summary>
    public const float SkidDrift = 80f;
    /// <summary>Пока заносит, руль работает на эту долю.</summary>
    public const float SkidSteerFactor = 0.35f;
    /// <summary>Разовая потеря скорости при въезде в лужу.</summary>
    public const float SkidSpeedFactor = 0.8f;
    /// <summary>Пока заносит, скорость не выше этой доли максимальной.</summary>
    public const float SkidMaxSpeedFactor = 0.6f;
    /// <summary>У лужи рваные края — её хитбокс меньше картинки сильнее, чем у машин.</summary>
    public const int MudInset = 4;

    // Очки за заезд: сервер расставляет места по очкам, поэтому они тем больше, чем быстрее заезд
    public const int MaxRaceScore = 3000;
    public const int ScorePerSecond = 10;
    public const int MinRaceScore = 10;

    private readonly RaceWorld _world;
    private readonly List<TrafficCar> _cars = new();
    private readonly List<MudPatch> _mud = new();
    private readonly bool[] _hitObstacles;
    private float _slowdownSecondsRemaining;
    private float _velX;
    private int _skidDir;
    private int _lastMudId;

    public PlayerRace(RaceWorld world) : this(world, []) { }

    internal PlayerRace(RaceWorld world, IReadOnlyList<RaceObstacle> obstacles)
    {
        _world = world;
        ObstaclePositions = new ObstaclePositions(obstacles);
        _hitObstacles = new bool[obstacles.Count];
        Reset();
    }

    public float Distance { get; private set; }
    public float Speed { get; private set; }
    public float CarX { get; private set; }
    public bool Finished { get; private set; }
    /// <summary>Время заезда в секундах — с сигнала «старт».</summary>
    public float RaceTime { get; private set; }
    /// <summary>Сколько раз врезались в машины.</summary>
    public int Hits { get; private set; }
    /// <summary>Очки за заезд (отправляются на сервер при финише).</summary>
    public int Score => Math.Max(MinRaceScore, MaxRaceScore - (int)(RaceTime * ScorePerSecond));
    public float SpinTime { get; private set; }
    public float SkidTime { get; private set; }
    public float BlinkTime { get; private set; }

    public RacerFlags Flags =>
        (SpinTime > 0 ? RacerFlags.Spinning : 0)
        | (SkidTime > 0 ? RacerFlags.Skidding : 0)
        | (BlinkTime > 0 ? RacerFlags.Blinking : 0)
        | (Finished ? RacerFlags.Finished : 0);

    /// <summary>Мировая Y нижнего края машины: низ экрана — это Distance, машина нарисована на CarScreenY.</summary>
    public float CarBottom => Distance + TrackConfig.ScreenHeight - TrackConfig.CarScreenY - TrackConfig.CarHeight;
    internal ObstaclePositions ObstaclePositions { get; }

    public void Reset()
    {
        Distance = TrackConfig.StartDistance;
        Speed = 0;
        CarX = _world.Config.PlayerStartX;
        Finished = false;
        RaceTime = 0;
        _slowdownSecondsRemaining = 0;
        ObstaclePositions.Reset();
        Array.Clear(_hitObstacles);
        Hits = 0;
        SpinTime = SkidTime = BlinkTime = 0;
        _velX = 0;
        _skidDir = 0;
        _lastMudId = -1;
    }

    /// <param name="dt">Шаг кадра, с.</param>
    /// <param name="time">Время от старта заезда — по нему стоят машины потока (у всех игроков одинаково).</param>
    public void Update(float dt, RaceInput input, float time)
    {
        SpinTime = Math.Max(0, SpinTime - dt);
        SkidTime = Math.Max(0, SkidTime - dt);
        BlinkTime = Math.Max(0, BlinkTime - dt);

        if (Finished)
        {
            // после финиша управление отключено: машина сама катится дальше и плавно тормозит до остановки
            Speed = Math.Max(0, Speed - FinishBrakeDeceleration * dt);
            MoveSideways(dt, 0);
            Distance += Speed * dt;
            return;
        }

        RaceTime += dt;
        var spinning = SpinTime > 0;
        var skidding = SkidTime > 0;

        var slowdownTime = Math.Min(dt, _slowdownSecondsRemaining);
        if (input.Throttle && !spinning)
        {
            if (slowdownTime > 0)
                Speed = Math.Min(Speed + Acceleration * slowdownTime, MaxSpeed * SlowdownSpeedFactor);

            Speed += Acceleration * (dt - slowdownTime);
        }
        else
        {
            Speed -= (input.Brake ? BrakeDeceleration : CoastDeceleration) * dt;
        }
        if (spinning) Speed -= SpinDeceleration * dt;
        if (skidding && Speed > MaxSpeed * SkidMaxSpeedFactor)
            Speed = Math.Max(MaxSpeed * SkidMaxSpeedFactor, Speed - BrakeDeceleration * dt);
        Speed = Math.Clamp(Speed, 0, MaxSpeed);
        _slowdownSecondsRemaining -= slowdownTime;

        var previousX = CarX;
        var previousDistance = Distance;
        var steer = 0f;
        if (Speed > 0 && !spinning)
            steer = input.Steer * SteerSpeed * (skidding ? SkidSteerFactor : 1f);
        if (Speed > 0 && skidding)
            steer += _skidDir * SkidDrift;
        MoveSideways(dt, steer);

        Distance += Speed * dt;

        UpdateObstacles(dt, previousX, previousDistance);
        HitTraffic(time);
        HitMud();

        if (Distance >= _world.Config.FinishDistance)
        {
            Finished = true; // время заезда зафиксировано, машина докатывается сама
            Console.WriteLine($"[Race] Игрок финишировал: {RaceTime:F2} c, ударов: {Hits}");
        }
    }

    /// <summary>Боковое движение: руль + затухающий отброс. Отброшенная в бордюр машина отскакивает и теряет скорость.</summary>
    private void MoveSideways(float dt, float steer)
    {
        CarX += (steer + _velX) * dt;
        _velX *= MathF.Exp(-LateralDamping * dt);

        var half = TrackConfig.CarWidth / 2f;
        float min = _world.Config.RoadLeft + half, max = _world.Config.RoadRight - half;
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

    private void HitTraffic(float time)
    {
        if (BlinkTime > 0)
            return; // после удара машина неуязвима, пока мигает

        const float inset = TrackConfig.HitboxInset;
        float left = CarX - TrackConfig.CarWidth / 2f + inset, right = CarX + TrackConfig.CarWidth / 2f - inset;
        float bottom = CarBottom + inset, top = CarBottom + TrackConfig.CarHeight - inset;

        _world.Traffic.Collect(_cars, bottom, top, time);
        foreach (var car in _cars)
        {
            var overlapX = Math.Min(right, car.X + car.Width / 2f - inset) - Math.Max(left, car.X - car.Width / 2f + inset);
            var overlapY = Math.Min(top, car.WorldY + car.Height - inset) - Math.Max(bottom, car.WorldY + inset);
            if (overlapX <= 0 || overlapY <= 0)
                continue;

            Hit(car, overlapX, overlapY);
            return;
        }
    }

    private void Hit(TrafficCar car, float overlapX, float overlapY)
    {
        // отбрасывает от машины; если удар ровно по центру — в сторону по чётности id (одинаково при каждом запуске)
        var side = Math.Abs(CarX - car.X) > 0.5f ? Math.Sign(CarX - car.X) : (car.Id % 2 == 0 ? 1 : -1);

        if (overlapX < overlapY)
        {
            // задели боком: расталкиваемся, короткий занос
            CarX += side * overlapX;
            _velX = side * SideKick;
            Speed *= SideHitSpeedFactor;
            SpinTime = Math.Max(SpinTime, SideSpinDuration);
        }
        else
        {
            var weAreAhead = CarBottom + TrackConfig.CarHeight / 2f > car.WorldY + car.Height / 2f;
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
            _velX = side * FrontKick;
            SpinTime = SpinDuration;
        }

        BlinkTime = BlinkDuration;
        Hits++;
    }

    private void HitMud()
    {
        float left = CarX - TrackConfig.CarWidth / 2f, right = CarX + TrackConfig.CarWidth / 2f;
        float bottom = CarBottom, top = CarBottom + TrackConfig.CarHeight;

        _world.Mud.Collect(_mud, bottom, top);
        foreach (var mud in _mud)
        {
            if (right <= mud.X + MudInset || left >= mud.X + mud.Width - MudInset
                || top <= mud.WorldY + MudInset || bottom >= mud.WorldY + mud.Height - MudInset)
                continue;
            if (mud.Id == _lastMudId)
                return; // всё ещё в той же луже — занос уже был

            _lastMudId = mud.Id;
            // сносит от центра лужи: въехал левым краем — тянет влево
            _skidDir = CarX >= mud.X + mud.Width / 2f ? 1 : -1;
            SkidTime = SkidDuration;
            Speed *= SkidSpeedFactor;
            return;
        }
    }

    private void UpdateObstacles(float dt, float previousX, float previousDistance)
    {
        for (var i = 0; i < ObstaclePositions.Obstacles.Count; i++)
        {
            var obstacle = ObstaclePositions.Obstacles[i];
            var previousObstacleX = ObstaclePositions[i];
            var obstacleX = ObstaclePositions.Advance(i, previousDistance, Distance, dt);

            if (_hitObstacles[i] || (Speed == 0 && obstacleX == previousObstacleX)
                || !obstacle.IntersectsCar(previousX, previousDistance, CarX, Distance, previousObstacleX, obstacleX))
                continue;

            _hitObstacles[i] = true;
            Speed *= SlowdownSpeedFactor;
            _slowdownSecondsRemaining = SlowdownDuration;
        }
    }
}

/// <summary>
/// Машина соперника по данным из сети. Пакеты приходят ~20 раз в секунду, поэтому между ними машина едет сама
/// по последней скорости, а к присланной позиции подтягивается плавно — без рывков.
/// </summary>
public sealed class RemoteRacer : IRacerView
{
    /// <summary>Если расхождение больше — не подтягиваем, а сразу ставим (например, после удара).</summary>
    private const float SnapDistance = 200f;
    private const float Smoothing = 12f;

    private int _startX = TrackConfig.ForwardLaneLeftX;
    private float _targetDistance;
    private float _targetX;

    public RemoteRacer() => Reset();

    public float Distance { get; private set; }
    public float CarX { get; private set; }
    public float Speed { get; private set; }
    public RacerFlags Flags { get; private set; }
    /// <summary>Пришло ли хоть одно состояние соперника.</summary>
    public bool HasState { get; private set; }
    internal ObstaclePositions ObstaclePositions { get; private set; } = new([]);

    public void Reset()
    {
        Distance = _targetDistance = TrackConfig.StartDistance;
        CarX = _targetX = _startX;
        Speed = 0;
        Flags = RacerFlags.None;
        HasState = false;
        ObstaclePositions.Reset();
    }

    internal void Reset(IReadOnlyList<RaceObstacle> obstacles, int startX)
    {
        _startX = startX;
        ObstaclePositions = new ObstaclePositions(obstacles);
        Reset();
    }

    public void Apply(float distance, float carX, float speed, RacerFlags flags)
    {
        if (!HasState || Math.Abs(distance - Distance) > SnapDistance)
        {
            Distance = distance;
            CarX = carX;
        }
        _targetDistance = distance;
        _targetX = carX;
        Speed = speed;
        Flags = flags;
        HasState = true;
    }

    public void Update(float dt)
    {
        var previousDistance = Distance;
        _targetDistance += Speed * dt;
        var k = 1 - MathF.Exp(-Smoothing * dt);
        Distance += (_targetDistance - Distance) * k;
        CarX += (_targetX - CarX) * k;
        for (var i = 0; i < ObstaclePositions.Obstacles.Count; i++)
            ObstaclePositions.Advance(i, previousDistance, Distance, dt);
    }
}
