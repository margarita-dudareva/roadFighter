using Npgsql;

namespace RoadFighter.Server.Data;

internal sealed record FriendRecord(long UserId, byte[] LoginEncrypted);

internal sealed class FriendRepository(NpgsqlDataSource dataSource)
{
    /// <summary>Создаёт взаимную дружбу. false — уже друзья.</summary>
    public async Task<bool> AddAsync(long userId, long friendId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            INSERT INTO friends (user_id, friend_id)
            VALUES (@a, @b), (@b, @a)
            ON CONFLICT DO NOTHING
            """);
        command.Parameters.AddWithValue("a", userId);
        command.Parameters.AddWithValue("b", friendId);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    /// <summary>Удаляет дружбу в обе стороны. false — друзьями не были.</summary>
    public async Task<bool> RemoveAsync(long userId, long friendId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            DELETE FROM friends
            WHERE (user_id = @a AND friend_id = @b) OR (user_id = @b AND friend_id = @a)
            """);
        command.Parameters.AddWithValue("a", userId);
        command.Parameters.AddWithValue("b", friendId);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> AreFriendsAsync(long userId, long friendId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT EXISTS (SELECT 1 FROM friends WHERE user_id = @a AND friend_id = @b)");
        command.Parameters.AddWithValue("a", userId);
        command.Parameters.AddWithValue("b", friendId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task<IReadOnlyList<FriendRecord>> ListAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT u.id, u.login_encrypted
            FROM friends f
            JOIN users u ON u.id = f.friend_id
            WHERE f.user_id = @id
            ORDER BY f.created_at
            """);
        command.Parameters.AddWithValue("id", userId);

        var result = new List<FriendRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new FriendRecord(reader.GetInt64(0), reader.GetFieldValue<byte[]>(1)));
        }

        return result;
    }
}
