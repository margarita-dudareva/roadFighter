namespace RoadFighter.Server.Games;

/// <summary>Настройки игровых комнат и наград (секция <c>Game</c>).</summary>
public sealed class GameOptions
{
    public const string SectionName = "Game";

    /// <summary>Период игрового цикла комнаты.</summary>
    public TimeSpan TickInterval { get; set; } = TimeSpan.FromMilliseconds(50);

    public TimeSpan CountdownDuration { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Не доехавшие за это время считаются сошедшими с дистанции (DNF).</summary>
    public TimeSpan RaceTimeLimit { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>Верхняя граница счёта, присылаемого клиентом.</summary>
    public int MaxScore { get; set; } = 1_000_000;

    /// <summary>Сколько очков даёт одну монету.</summary>
    public int ScorePerCoin { get; set; } = 10;

    public int WinBonusCoins { get; set; } = 50;

    public int StarterCoins { get; set; } = 500;

    public void Validate()
    {
        if (TickInterval <= TimeSpan.Zero || CountdownDuration < TimeSpan.Zero || RaceTimeLimit <= TimeSpan.Zero
            || MaxScore <= 0 || ScorePerCoin <= 0 || WinBonusCoins < 0 || StarterCoins < 0)
        {
            throw new InvalidOperationException($"Некорректные настройки секции {SectionName}.");
        }
    }
}
