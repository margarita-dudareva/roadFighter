using Npgsql;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Data;

/// <summary>
/// Таблица achievements: какие ачивки получил игрок и когда. Выдача идемпотентна — одну ачивку дважды не получить.
/// </summary>
internal sealed class AchievementRepository(NpgsqlDataSource dataSource)
{
    /// <summary>Выдаёт достижение и награду одним запросом. <c>null</c> — оно уже было у игрока.</summary>
    public async Task<AchievementInfo?> UnlockAsync(long userId, string code, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            WITH unlocked AS (
                INSERT INTO achievements (user_id, code)
                VALUES (@user_id, @code)
                ON CONFLICT (user_id, code) DO NOTHING
                RETURNING user_id, unlocked_at
            ), credited AS (
                INSERT INTO inventory (user_id, item_type, item_code, quantity)
                SELECT user_id, @coin_type, @coin_code, @reward FROM unlocked
                ON CONFLICT (user_id, item_type, item_code)
                DO UPDATE SET quantity = inventory.quantity + EXCLUDED.quantity
                RETURNING user_id
            )
            SELECT unlocked_at FROM unlocked JOIN credited USING (user_id)
            """);
        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("code", code);
        command.Parameters.AddWithValue("coin_type", (short)ItemType.Coins);
        command.Parameters.AddWithValue("coin_code", ItemCodes.Coins);
        command.Parameters.AddWithValue("reward", AchievementCodes.RewardCoins);

        var unlockedAt = (DateTime?)await command.ExecuteScalarAsync(cancellationToken);
        return unlockedAt is { } at ? new AchievementInfo(code, ToUnixMs(at)) : null;
    }

    public async Task<IReadOnlyList<AchievementInfo>> ListAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT code, unlocked_at FROM achievements WHERE user_id = @id ORDER BY unlocked_at");
        command.Parameters.AddWithValue("id", userId);

        var result = new List<AchievementInfo>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new AchievementInfo(reader.GetString(0), ToUnixMs(reader.GetDateTime(1))));
        }

        return result;
    }

    private static long ToUnixMs(DateTime utc) => new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeMilliseconds();
}
