using Npgsql;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Data;

internal sealed class AchievementRepository(NpgsqlDataSource dataSource)
{
    /// <summary>Выдаёт достижение. <c>null</c> — оно уже было у игрока.</summary>
    public async Task<AchievementInfo?> UnlockAsync(long userId, string code, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            INSERT INTO achievements (user_id, code)
            VALUES (@user_id, @code)
            ON CONFLICT DO NOTHING
            RETURNING unlocked_at
            """);
        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("code", code);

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
