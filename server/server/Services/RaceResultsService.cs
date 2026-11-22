using Microsoft.Extensions.Options;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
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
        var results = standings
            .Select(s => new RaceResultEntry(s.UserId, s.Login, s.Place, s.Score, s.Finished, IsBot(s.UserId) ? 0 : CalculateCoins(s, players), s.RaceTimeMs))
            .ToList();

        // Бот участвует в местах, но его в БД нет — сохраняем только людей.
        await scores.SaveRaceAsync(
            results.Where(r => !IsBot(r.UserId))
                .Select(r => new RaceRecord(r.UserId, r.Score, r.Place, players, r.Finished, r.CoinsEarned, track, r.RaceTimeMs))
                .ToList(),
            cancellationToken);
        return results;
    }

    public async Task GrantAchievementsAsync(IReadOnlyList<RaceResultEntry> results, CancellationToken cancellationToken)
    {
        var players = results.Count;
        foreach (var result in results.Where(r => r.Finished && !IsBot(r.UserId)))
        {
            await achievements.UnlockAsync(result.UserId, AchievementCodes.FirstRace, cancellationToken);
            if (result.Place == 1 && players > 1)
            {
                await achievements.UnlockAsync(result.UserId, AchievementCodes.FirstWin, cancellationToken);
            }

            if (result.Score >= 1000)
            {
                await achievements.UnlockAsync(result.UserId, AchievementCodes.Score1000, cancellationToken);
            }
        }
    }

    private static bool IsBot(long userId) => userId <= 0;

    private int CalculateCoins(RaceStanding standing, int players)
    {
        if (!standing.Finished)
        {
            return 0;
        }

        var winBonus = standing.Place == 1 && players > 1 ? options.Value.WinBonusCoins : 0;
        return (standing.Score / options.Value.ScorePerCoin) + winBonus;
    }
}
