namespace RoadFighter.Server.Games;

/// <summary>Настройки игровых комнат и наград (секция <c>Game</c>).</summary>
public sealed class GameOptions
{
    public const string SectionName = "Game";

    /// <summary>
    /// Период игрового цикла комнаты. Во время заезда каждый тик — один шаг симуляции
    /// (<see cref="Shared.Game.RaceRules.TickSeconds"/>, 1/30 с), поэтому в игре период тоже 1/30 с.
    /// Меньший период ускоряет время заезда (так делают тесты).
    /// </summary>
    public TimeSpan TickInterval { get; set; } = TimeSpan.FromSeconds(1.0 / 30);

    public TimeSpan CountdownDuration { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Не доехавшие за это время заезда (по часам симуляции) считаются сошедшими с дистанции (DNF).</summary>
    public TimeSpan RaceTimeLimit { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>Длина трассы в кусках. Меняют только тесты, чтобы заезд длился пару секунд.</summary>
    public int TrackPieces { get; set; } = Shared.Game.RaceRules.DefaultTrackPieces;

    /// <summary>Если хост запускает гонку один — вторым участником будет бот.</summary>
    public bool BotsEnabled { get; set; } = true;

    /// <summary>Максимальная скорость бота относительно базовой машины (чуть медленнее — чтобы его можно было обогнать).</summary>
    public float BotSpeedFactor { get; set; } = 0.92f;

    /// <summary>Сколько ждать соперника в быстром поиске, прежде чем дать игроку бота. Infinite — не давать.</summary>
    public TimeSpan QuickMatchBotDelay { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Сколько очков даёт одну монету.</summary>
    public int ScorePerCoin { get; set; } = 10;

    public int WinBonusCoins { get; set; } = 50;

    public int StarterCoins { get; set; } = 500;

    public void Validate()
    {
        if (TickInterval <= TimeSpan.Zero || CountdownDuration < TimeSpan.Zero || RaceTimeLimit <= TimeSpan.Zero
            || TrackPieces < 3 || BotSpeedFactor <= 0
            || ScorePerCoin <= 0 || WinBonusCoins < 0 || StarterCoins < 0)
        {
            throw new InvalidOperationException($"Некорректные настройки секции {SectionName}.");
        }
    }
}
