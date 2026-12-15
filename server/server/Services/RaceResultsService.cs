using Microsoft.Extensions.Options;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Services;

/// <summary>Итоги гонки: запись в scores, начисление монет, выдача достижений.</summary>
internal sealed class RaceResultsService(
    ScoreRepository scores,
    InventoryRepository inventory,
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
                CalculateCoins(s, players, botWon), s.RaceTimeMs, s.Driving.CoinsCollected, s.Driving.CoinsTotal, s.Driving.BolideCaught))
            .ToList();

        // Бот участвует в местах, но его в БД нет — сохраняем только людей.
        await scores.SaveRaceAsync(
            results.Where(r => !IsBot(r.UserId))
                .Select(r => new RaceRecord(r.UserId, r.Score, r.Place, players, r.Finished, r.CoinsEarned, track, r.RaceTimeMs))
                .ToList(),
            cancellationToken);

        // Пойманный болид — в коллекцию (повторно тот же болид не добавляется).
        foreach (var standing in standings.Where(s => s.Driving.BolideCaught && !IsBot(s.UserId)))
            await inventory.AddBolideAsync(standing.UserId, track, cancellationToken);
        return results;
    }

    public async Task GrantAchievementsAsync(IReadOnlyList<RaceStanding> standings, CancellationToken cancellationToken)
    {
        foreach (var standing in standings.Where(s => !IsBot(s.UserId)))
        {
            foreach (var (seconds, code) in AchievementCodes.CleanDrivingMilestones)
                if (standing.Driving.LongestCleanDrivingTicks >= seconds * RaceRules.TickRate)
                    await achievements.UnlockAsync(standing.UserId, code, cancellationToken);

            // болид попадает в коллекцию и без финиша — значит, и коллекция может собраться без финиша
            if (standing.Driving.BolideCaught
                && await inventory.CountBolidesAsync(standing.UserId, cancellationToken) >= BolideCollection.Total)
                await achievements.UnlockAsync(standing.UserId, AchievementCodes.AllBolides, cancellationToken);

            if (!standing.Finished)
                continue;

            if (standing.Driving.TrafficHits == 0)
                await achievements.UnlockAsync(standing.UserId, AchievementCodes.NoTrafficHits, cancellationToken);
            if (standing.Driving.CoinsTotal > 0 && standing.Driving.CoinsCollected == standing.Driving.CoinsTotal)
                await achievements.UnlockAsync(standing.UserId, AchievementCodes.AllRaceCoins, cancellationToken);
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

    /// <summary>
    /// Монеты на счёт: подобранные на трассе — всегда (их игрок собрал сам), награда за очки и победу — только
    /// доехавшим и только если не победил бот.
    /// </summary>
    private int CalculateCoins(RaceStanding standing, int players, bool botWon)
    {
        if (IsBot(standing.UserId))
        {
            return 0;
        }

        // подобранные монеты и пойманный болид — призы самой езды, их получают всегда
        var picked = standing.Driving.CoinsCollected * RaceRules.CoinValue
            + (standing.Driving.BolideCaught ? RaceRules.BolidePrizeCoins : 0);
        if (!standing.Finished || botWon)
        {
            return picked;
        }

        var winBonus = !standing.Cooperative && standing.Place == 1 && players > 1 ? options.Value.WinBonusCoins : 0;
        return picked + (standing.Score / options.Value.ScorePerCoin) + winBonus;
    }
}
