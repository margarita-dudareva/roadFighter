using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Games;

/// <summary>Игрок в комнате или в очереди быстрого поиска.</summary>
internal sealed record RoomPlayer(long UserId, string Login, ClientSession Session);

/// <summary>Место игрока по итогам гонки (до начисления наград).</summary>
internal sealed record RaceStanding(long UserId, string Login, int Place, int Score, bool Finished, int RaceTimeMs,
    RaceDrivingStats Driving, bool Cooperative = false);

/// <param name="CoinsTotal">Сколько монет было на трассе этого заезда.</param>
internal readonly record struct RaceDrivingStats(int TrafficHits, int Skids, int LongestCleanDrivingTicks, int CoinsCollected = 0, int CoinsTotal = 0,
    bool BolideCaught = false);

/// <summary>Сохраняет итоги гонки и начисляет награды.</summary>
internal interface IRaceResultsRecorder
{
    /// <summary>Сохраняет результаты и начисляет монеты.</summary>
    Task<IReadOnlyList<RaceResultEntry>> RecordAsync(int roomId, Track track, IReadOnlyList<RaceStanding> standings, CancellationToken cancellationToken);

    /// <summary>Выдаёт достижения — вызывается после того, как игроки получили итоги.</summary>
    Task GrantAchievementsAsync(IReadOnlyList<RaceStanding> standings, CancellationToken cancellationToken);
}
