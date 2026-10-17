using Npgsql;
using RoadFighter.Server.Security;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Data;

internal sealed record UserRecord(long Id, byte[] LoginEncrypted, byte[] PasswordHash, byte[] PasswordSalt, int PasswordIterations);

internal sealed record StarterItem(ItemType Type, string Code, int Quantity, bool Equipped);

internal sealed class UserRepository(NpgsqlDataSource dataSource)
{
    /// <summary>Создаёт пользователя вместе со стартовым инвентарём (в одной транзакции).</summary>
    /// <returns>Id пользователя или <c>null</c>, если логин уже занят.</returns>
    public async Task<long?> CreateAsync(
        byte[] loginHash,
        byte[] loginEncrypted,
        PasswordHash password,
        IReadOnlyCollection<StarterItem> starterItems,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        long? userId;
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO users (login_hash, login_encrypted, password_hash, password_salt, password_iterations)
            VALUES (@login_hash, @login_encrypted, @password_hash, @password_salt, @iterations)
            ON CONFLICT (login_hash) DO NOTHING
            RETURNING id
            """,
            connection,
            transaction))
        {
            insert.Parameters.AddWithValue("login_hash", loginHash);
            insert.Parameters.AddWithValue("login_encrypted", loginEncrypted);
            insert.Parameters.AddWithValue("password_hash", password.Hash);
            insert.Parameters.AddWithValue("password_salt", password.Salt);
            insert.Parameters.AddWithValue("iterations", password.Iterations);
            userId = (long?)await insert.ExecuteScalarAsync(cancellationToken);
        }

        if (userId is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        await using var batch = new NpgsqlBatch(connection, transaction);
        foreach (var item in starterItems)
        {
            var command = new NpgsqlBatchCommand(
                "INSERT INTO inventory (user_id, item_type, item_code, quantity, equipped) VALUES ($1, $2, $3, $4, $5)");
            command.Parameters.AddWithValue(userId.Value);
            command.Parameters.AddWithValue((short)item.Type);
            command.Parameters.AddWithValue(item.Code);
            command.Parameters.AddWithValue(item.Quantity);
            command.Parameters.AddWithValue(item.Equipped);
            batch.BatchCommands.Add(command);
        }

        if (batch.BatchCommands.Count > 0)
        {
            await batch.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return userId;
    }

    public async Task<UserRecord?> FindByLoginHashAsync(byte[] loginHash, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT id, login_encrypted, password_hash, password_salt, password_iterations
            FROM users
            WHERE login_hash = @login_hash
            """);
        command.Parameters.AddWithValue("login_hash", loginHash);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new UserRecord(
            reader.GetInt64(0),
            reader.GetFieldValue<byte[]>(1),
            reader.GetFieldValue<byte[]>(2),
            reader.GetFieldValue<byte[]>(3),
            reader.GetInt32(4));
    }

    public async Task<UserRecord?> FindByIdAsync(long id, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT id, login_encrypted, password_hash, password_salt, password_iterations
            FROM users
            WHERE id = @id
            """);
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new UserRecord(
            reader.GetInt64(0),
            reader.GetFieldValue<byte[]>(1),
            reader.GetFieldValue<byte[]>(2),
            reader.GetFieldValue<byte[]>(3),
            reader.GetInt32(4));
    }

    public async Task TouchLastLoginAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("UPDATE users SET last_login_at = now() WHERE id = @id");
        command.Parameters.AddWithValue("id", userId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
