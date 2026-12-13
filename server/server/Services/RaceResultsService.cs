using Microsoft.Extensions.Options;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Services;

/// <summary>Итоги гонки: запись в scores, начисление монет, выдача достижений.</summary>
internal sealed class RaceResultsService(
    ScoreRepository scores,
    AchievementService achievements,
    IOptions<GameOptions> options) : IRaceResultsRecorder
{
    public async Task<IReadOnlyList<RaceResultEntry>> RecordAsync(
        int roomId,
        Track track,
        IReadOnlyList<RaceStanding> standings,
        CancellationToken cancellationToken)
    {
        var players = standings.Count;
        var botWon = standings.Any(s => s.Finished && !s.Cooperative && s.Place == 1 && IsBot(s.UserId));
        var results = standings
            .Select(s => new RaceResultEntry(s.UserId, s.Login, s.Place, s.Score, s.Finished,
                CalculateCoins(s, players, botWon), s.RaceTimeMs))
            .ToList();

        // Бот участвует в местах, но его в БД нет — сохраняем только людей.
        await scores.SaveRaceAsync(
            results.Where(r => !IsBot(r.UserId))
                .Select(r => new RaceRecord(r.UserId, r.Score, r.Place, players, r.Finished, r.CoinsEarned, track, r.RaceTimeMs))
                .ToList(),
            cancellationToken);
        return results;
    }

    public async Task GrantAchievementsAsync(IReadOnlyList<RaceStanding> standings, CancellationToken cancellationToken)
    {
        foreach (var standing in standings.Where(s => !IsBot(s.UserId)))
        {
            foreach (var (seconds, code) in AchievementCodes.CleanDrivingMilestones)
                if (standing.Driving.LongestCleanDrivingTicks >= seconds * RaceRules.TickRate)
                    await achievements.UnlockAsync(standing.UserId, code, cancellationToken);

            if (!standing.Finished)
                continue;

            if (standing.Driving.TrafficHits == 0)
                await achievements.UnlockAsync(standing.UserId, AchievementCodes.NoTrafficHits, cancellationToken);
            if (standing.Driving.Skids == 0)
                await achievements.UnlockAsync(standing.UserId, AchievementCodes.NoSkids, cancellationToken);
            if (await scores.HasFinishedAllTracksAsync(standing.UserId, cancellationToken))
                await achievements.UnlockAsync(standing.UserId, AchievementCodes.AllTracksFinished, cancellationToken);

            await achievements.UnlockAsync(standing.UserId, AchievementCodes.FirstRace, cancellationToken);
            if (!standing.Cooperative && standing.Place == 1 && standings.Count > 1)
                await achievements.UnlockAsync(standing.UserId, AchievementCodes.FirstWin, cancellationToken);
            if (standing.Score >= 1000)
                await achievements.UnlockAsync(standing.UserId, AchievementCodes.Score1000, cancellationToken);
        }
    }

    private static bool IsBot(long userId) => userId <= 0;

    private int CalculateCoins(RaceStanding standing, int players, bool botWon)
    {
        if (!standing.Finished || botWon || IsBot(standing.UserId))
        {
            return 0;
        }

        var winBonus = !standing.Cooperative && standing.Place == 1 && players > 1 ? options.Value.WinBonusCoins : 0;
        return (standing.Score / options.Value.ScorePerCoin) + winBonus;
    }
}
