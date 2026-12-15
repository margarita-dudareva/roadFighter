using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>Улучшение машины из магазина.</summary>
public enum UpgradeKind : byte
{
    MaxSpeed = 1,
    Acceleration = 2,
    Handling = 3,
}

/// <summary>Уровни улучшений игрока (0 — не куплено, максимум <see cref="CarUpgrades.MaxLevel"/>).</summary>
public readonly record struct UpgradeLevels(byte MaxSpeed, byte Acceleration, byte Handling)
{
    public static UpgradeLevels None => default;

    public byte this[UpgradeKind kind] => kind switch
    {
        UpgradeKind.MaxSpeed => MaxSpeed,
        UpgradeKind.Acceleration => Acceleration,
        UpgradeKind.Handling => Handling,
        _ => 0,
    };

    public UpgradeLevels With(UpgradeKind kind, byte level) => kind switch
    {
        UpgradeKind.MaxSpeed => this with { MaxSpeed = level },
        UpgradeKind.Acceleration => this with { Acceleration = level },
        UpgradeKind.Handling => this with { Handling = level },
        _ => this,
    };
}

/// <summary>
/// Магазин улучшений: что даёт каждый уровень и сколько он стоит. Сервер по этим числам проверяет покупку и считает
/// характеристики машины в заезде, клиент — показывает магазин и предсказывает свою машину.
/// Уровни хранятся в инвентаре (тип «улучшение», количество = уровень).
/// </summary>
public static class CarUpgrades
{
    public const byte MaxLevel = 3;

    /// <summary>Прибавка за уровень: скорость +4 %, разгон +12 %, управляемость (скорость руля) +10 %.</summary>
    public const float SpeedPerLevel = 0.04f;
    public const float AccelerationPerLevel = 0.12f;
    public const float HandlingPerLevel = 0.10f;

    public static IReadOnlyList<UpgradeKind> All { get; } = [UpgradeKind.MaxSpeed, UpgradeKind.Acceleration, UpgradeKind.Handling];

    public static bool IsValid(UpgradeKind kind) => kind is >= UpgradeKind.MaxSpeed and <= UpgradeKind.Handling;

    /// <summary>Цена уровня <paramref name="level"/> (1…3): 800, 1600, 3200 монет.</summary>
    public static int PriceFor(byte level) => 800 << (Math.Clamp((int)level, 1, MaxLevel) - 1);

    public static string CodeFor(UpgradeKind kind) => kind switch
    {
        UpgradeKind.MaxSpeed => "upgrade_speed",
        UpgradeKind.Acceleration => "upgrade_acceleration",
        UpgradeKind.Handling => "upgrade_handling",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string NameFor(UpgradeKind kind) => kind switch
    {
        UpgradeKind.MaxSpeed => "Максимальная скорость",
        UpgradeKind.Acceleration => "Разгон",
        UpgradeKind.Handling => "Управляемость",
        _ => kind.ToString(),
    };

    /// <summary>Уровни улучшений из инвентаря (лишнее и неизвестное игнорируется, уровень не больше максимального).</summary>
    public static UpgradeLevels LevelsFrom(IEnumerable<InventoryItemInfo> items)
    {
        var levels = UpgradeLevels.None;
        foreach (var item in items.Where(i => i.Type == ItemType.Upgrade))
        {
            foreach (var kind in All)
            {
                if (item.Code == CodeFor(kind))
                    levels = levels.With(kind, (byte)Math.Clamp(item.Quantity, 0, MaxLevel));
            }
        }
        return levels;
    }

    /// <summary>Характеристики машины с улучшениями.</summary>
    public static CarStats Apply(CarStats stats, UpgradeLevels levels) => new(
        stats.MaxSpeed * (1 + SpeedPerLevel * levels.MaxSpeed),
        stats.Acceleration * (1 + AccelerationPerLevel * levels.Acceleration),
        stats.SteerSpeed * (1 + HandlingPerLevel * levels.Handling));
}
