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

    private readonly TrackConfig _config;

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
    private bool _started;

    public void Reset()
    {
        Distance = TrackConfig.StartDistance;
        Speed = 0;
        CarX = TrackConfig.ForwardLaneLeftX;
        Finished = false;
        RaceTime = 0;
        _started = false;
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

        if (input.Throttle) Speed += Acceleration * dt;
        else if (input.Brake) Speed -= BrakeDeceleration * dt;
        else Speed -= CoastDeceleration * dt;
        Speed = Math.Clamp(Speed, 0, MaxSpeed);

        // рулить можно только в движении
        if (Speed > 0)
        {
            var half = TrackConfig.CarWidth / 2f;
            CarX = Math.Clamp(CarX + input.Steer * SteerSpeed * dt,
                TrackConfig.AsphaltLeft + half, TrackConfig.AsphaltRight - half);
        }

        Distance += Speed * dt;

        if (Distance >= _config.FinishDistance)
        {
            Finished = true; // время заезда зафиксировано, машина докатывается сама
            Console.WriteLine($"[Race] Игрок финишировал: {RaceTime:F2} c");
        }
    }
}
