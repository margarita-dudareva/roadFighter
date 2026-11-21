namespace RoadFighter.Client.Game;

/// <summary>Ввод игрока за один кадр: газ, тормоз, руль (-1 влево, 0, +1 вправо).</summary>
public readonly record struct RaceInput(bool Throttle, bool Brake, int Steer);

/// <summary>
/// Состояние заезда одного игрока. Только логика, без отрисовки — позже переедет на сервер.
/// Все скорости — пиксели виртуального экрана в секунду.
/// </summary>
public sealed class PlayerRace
{
    public const float MaxSpeed = 360f;
    public const float Acceleration = 140f;
    public const float BrakeDeceleration = 320f;
    public const float CoastDeceleration = 50f;
    public const float SteerSpeed = 110f;
    /// <summary>Торможение после финиша: от максимальной скорости машина проедет ещё около 200 пикселей.</summary>
    public const float FinishBrakeDeceleration = 320f;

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

    public PlayerRace(TrackConfig config)
    {
        _config = config;
        Reset();
    }

    /// <summary>Сколько пикселей проехал игрок (от линии старта; до неё — отрицательное).</summary>
    public float Distance { get; private set; }
    public float Speed { get; private set; }
    /// <summary>X центра машины внутри своей половины экрана.</summary>
    public float CarX { get; private set; }
    public bool Finished { get; private set; }
    /// <summary>Время заезда в секундах: от первого нажатия газа до финиша.</summary>
    public float RaceTime { get; private set; }
    internal IReadOnlyList<RaceObstacle> Obstacles { get; private set; } = [];

    private bool _started;

    internal float GetObstacleX(int index) => _obstacleStates[index].X;

    public void Reset()
    {
        Distance = TrackConfig.StartDistance;
        Speed = 0;
        CarX = TrackConfig.ForwardLaneLeftX;
        Finished = false;
        RaceTime = 0;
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
    }

    public void Update(float dt, RaceInput input)
    {
        if (Finished)
        {
            // после финиша управление отключено: машина сама катится дальше и плавно тормозит до остановки
            Speed = Math.Max(0, Speed - FinishBrakeDeceleration * dt);
            Distance += Speed * dt;
            return;
        }

        if (input.Throttle) _started = true;
        if (_started) RaceTime += dt;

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
        {
            Finished = true; // время заезда зафиксировано, машина докатывается сама
            Console.WriteLine($"[Race] Игрок финишировал: {RaceTime:F2} c");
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
