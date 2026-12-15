namespace RoadFighter.Shared.Game;

/// <summary>
/// Ввод игрока за один тик: газ, тормоз, руль (-1 влево, 0, +1 вправо) и передача. По сети — один байт.
/// <paramref name="LowGear"/>: низкая передача — быстрый разгон, но потолок скорости ниже (см. <see cref="Racer.LowGearMaxSpeedFactor"/>).
/// </summary>
public readonly record struct RaceInput(bool Throttle, bool Brake, int Steer, bool LowGear = false)
{
    private const byte ThrottleBit = 1, BrakeBit = 2, LeftBit = 4, RightBit = 8, LowGearBit = 16;

    public static RaceInput None => default;

    public byte Pack() => (byte)(
        (Throttle ? ThrottleBit : 0)
        | (Brake ? BrakeBit : 0)
        | (Steer < 0 ? LeftBit : 0)
        | (Steer > 0 ? RightBit : 0)
        | (LowGear ? LowGearBit : 0));

    /// <summary>Лишние биты игнорируются; «влево и вправо сразу» — руль прямо.</summary>
    public static RaceInput Unpack(byte bits) => new(
        (bits & ThrottleBit) != 0,
        (bits & BrakeBit) != 0,
        ((bits & RightBit) != 0 ? 1 : 0) - ((bits & LeftBit) != 0 ? 1 : 0),
        (bits & LowGearBit) != 0);
}

/// <summary>
/// Характеристики машины. Базовые — у стартовой машины; улучшения из магазина их повышают.
/// Сервер считает физику с ними, клиент — то же самое для предсказания своей машины.
/// </summary>
public sealed record CarStats(float MaxSpeed, float Acceleration, float SteerSpeed)
{
    public static CarStats Base { get; } = new(360f, 140f, 110f);
}
