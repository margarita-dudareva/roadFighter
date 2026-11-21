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

<<<<<<< HEAD
    private const float SpeedAfterSkidHit = 0.5f;
    private const float AccelerationLockDuration = 2f;
    private const float SkidDuration = 5f;
    private const float SkidLateralSpeed = SteerSpeed * 0.5f;
    private const float SlowdownSpeedFactor = 0.5f;
    private const float SlowdownDuration = 3f;

    private readonly TrackConfig _config;
    private (float X, bool Hit)[] _obstacleStates = [];
    private float _accelerationLockSecondsRemaining;
    private float _skidSecondsRemaining;
    private float _slowdownSecondsRemaining;
    private int _skidDirection;
=======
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
>>>>>>> a7ce16399bed5807de415fb73106bfdfcbdeda00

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
    private float _velX;
    private int _skidDir;
    private int _lastMudId;

    public PlayerRace(RaceWorld world)
    {
        _world = world;
        Reset();
    }

    public float Distance { get; private set; }
    public float Speed { get; private set; }
    public float CarX { get; private set; }
    public bool Finished { get; private set; }
    /// <summary>Время заезда в секундах — с сигнала «старт».</summary>
    public float RaceTime { get; private set; }
<<<<<<< HEAD
    internal IReadOnlyList<RaceObstacle> Obstacles { get; private set; } = [];

    private bool _started;
=======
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
>>>>>>> a7ce16399bed5807de415fb73106bfdfcbdeda00

    internal float GetObstacleX(int index) => _obstacleStates[index].X;

    public void Reset()
    {
        Distance = TrackConfig.StartDistance;
        Speed = 0;
        CarX = TrackConfig.ForwardLaneLeftX;
        Finished = false;
        RaceTime = 0;
<<<<<<< HEAD
        _started = false;
        _accelerationLockSecondsRemaining = 0;
        _skidSecondsRemaining = 0;
        _slowdownSecondsRemaining = 0;
        _skidDirection = 0;
        _obstacleStates = new (float X, bool Hit)[Obstacles.Count];
        for (var i = 0; i < Obstacles.Count; i++)
            _obstacleStates[i].X = Obstacles[i].Placement.StartX;
    }

    internal void Reset(IReadOnlyList<RaceObstacle> obstacles)
    {
        Obstacles = obstacles;
        Reset();
=======
        Hits = 0;
        SpinTime = SkidTime = BlinkTime = 0;
        _velX = 0;
        _skidDir = 0;
        _lastMudId = -1;
>>>>>>> a7ce16399bed5807de415fb73106bfdfcbdeda00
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

<<<<<<< HEAD
        var accelerationLockTime = Math.Min(dt, _accelerationLockSecondsRemaining);
        var slowdownTime = Math.Min(dt, _slowdownSecondsRemaining);
        if (input.Throttle)
        {
            if (input.Brake)
                Speed = Math.Max(0, Speed - BrakeDeceleration * accelerationLockTime);

            var limitedAccelerationTime = Math.Max(0, slowdownTime - accelerationLockTime);
            if (limitedAccelerationTime > 0)
            {
                Speed = Math.Min(Speed + Acceleration * limitedAccelerationTime, MaxSpeed * SlowdownSpeedFactor);
            }

            Speed += Acceleration * (dt - accelerationLockTime - limitedAccelerationTime);
        }
        else
        {
            Speed -= (input.Brake ? BrakeDeceleration : CoastDeceleration) * dt;
        }
        Speed = Math.Clamp(Speed, 0, MaxSpeed);
        _accelerationLockSecondsRemaining -= accelerationLockTime;
        _slowdownSecondsRemaining -= slowdownTime;

        var previousX = CarX;
        var previousDistance = Distance;
        var skidTime = Math.Min(dt, _skidSecondsRemaining);
        var lateralMovement = GetLateralMovement(dt, input.Steer, skidTime);
        _skidSecondsRemaining -= skidTime;
        // Руление и снос ограничены краями асфальта.
        if (Speed > 0)
        {
            var half = TrackConfig.CarWidth / 2f;
            CarX = Math.Clamp(CarX + lateralMovement,
                TrackConfig.AsphaltLeft + half, TrackConfig.AsphaltRight - half);
        }

        Distance += Speed * dt;

        UpdateObstacles(dt, previousX, previousDistance, input.Steer);

        if (Distance >= _config.FinishDistance)
=======
        if (input.Throttle && !spinning) Speed += Acceleration * dt;
        else if (input.Brake) Speed -= BrakeDeceleration * dt;
        else Speed -= CoastDeceleration * dt;
        if (spinning) Speed -= SpinDeceleration * dt;
        if (skidding && Speed > MaxSpeed * SkidMaxSpeedFactor)
            Speed = Math.Max(MaxSpeed * SkidMaxSpeedFactor, Speed - BrakeDeceleration * dt);
        Speed = Math.Clamp(Speed, 0, MaxSpeed);

        // рулить можно только в движении; пока крутит — руль не работает, на грязи — работает хуже и сносит
        var steer = 0f;
        if (Speed > 0 && !spinning)
            steer = input.Steer * SteerSpeed * (skidding ? SkidSteerFactor : 1f);
        if (Speed > 0 && skidding)
            steer += _skidDir * SkidDrift;
        MoveSideways(dt, steer);

        Distance += Speed * dt;

        HitTraffic(time);
        HitMud();

        if (Distance >= _world.Config.FinishDistance)
>>>>>>> a7ce16399bed5807de415fb73106bfdfcbdeda00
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
        float min = TrackConfig.AsphaltLeft + half, max = TrackConfig.AsphaltRight - half;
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

    private float GetLateralMovement(float dt, int steer, float skidTime)
    {
        var steeringMovement = steer * SteerSpeed * dt;
        if (skidTime <= 0)
            return steeringMovement;

        // Снос добавляется к рулению и постепенно затухает.
        var skidStrength = (_skidSecondsRemaining - skidTime / 2f) / SkidDuration;
        return steeringMovement + _skidDirection * SkidLateralSpeed * skidStrength * skidTime;
    }

    private void UpdateObstacles(float dt, float previousX, float previousDistance, int steer)
    {
        for (var i = 0; i < Obstacles.Count; i++)
        {
            var obstacle = Obstacles[i];
            ref var state = ref _obstacleStates[i];
            var previousObstacleX = state.X;
            state.X = obstacle.AdvanceX(previousObstacleX, previousDistance, Distance, dt);

            if (state.Hit || (Speed == 0 && state.X == previousObstacleX)
                || !obstacle.IntersectsCar(previousX, previousDistance, CarX, Distance, previousObstacleX, state.X))
                continue;

            state.Hit = true;
            switch (obstacle.Info.Definition.Effect)
            {
                case ObstacleEffect.Skid:
                    Speed *= SpeedAfterSkidHit;
                    _accelerationLockSecondsRemaining = AccelerationLockDuration;
                    _skidSecondsRemaining = SkidDuration;
                    _skidDirection = steer == 0 ? Random.Shared.Next(2) * 2 - 1 : Math.Sign(steer);
                    break;
                case ObstacleEffect.Slowdown:
                    Speed *= SlowdownSpeedFactor;
                    _slowdownSecondsRemaining = SlowdownDuration;
                    break;
            }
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

    private float _targetDistance;
    private float _targetX;

    public RemoteRacer() => Reset();

    public float Distance { get; private set; }
    public float CarX { get; private set; }
    public float Speed { get; private set; }
    public RacerFlags Flags { get; private set; }
    /// <summary>Пришло ли хоть одно состояние соперника.</summary>
    public bool HasState { get; private set; }

    public void Reset()
    {
        Distance = _targetDistance = TrackConfig.StartDistance;
        CarX = _targetX = TrackConfig.ForwardLaneLeftX;
        Speed = 0;
        Flags = RacerFlags.None;
        HasState = false;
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
        _targetDistance += Speed * dt;
        var k = 1 - MathF.Exp(-Smoothing * dt);
        Distance += (_targetDistance - Distance) * k;
        CarX += (_targetX - CarX) * k;
    }
}
