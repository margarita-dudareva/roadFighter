using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace RoadFighter.Server.Data;

/// <summary>Создаёт базу (если её нет) и схему таблиц при старте сервера.</summary>
internal sealed class DatabaseInitializer(
    NpgsqlDataSource dataSource,
    IOptions<DatabaseOptions> options,
    ILogger<DatabaseInitializer> logger)
{
    private const string SchemaResource = "RoadFighter.Server.Data.Schema.sql";

    // Произвольный ключ advisory-lock: несколько серверов на одной БД не создают схему одновременно.
    private const long SchemaLockKey = 0x5246_5343;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (options.Value.CreateDatabaseIfMissing)
        {
            await EnsureDatabaseExistsAsync(cancellationToken);
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var lockCommand = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@key)", connection, transaction))
        {
            lockCommand.Parameters.AddWithValue("key", SchemaLockKey);
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var schemaCommand = new NpgsqlCommand(LoadSchema(), connection, transaction))
        {
            await schemaCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Схема БД готова: {Database} на {Host}.", connection.Database, connection.Host);
    }

    private async Task EnsureDatabaseExistsAsync(CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(options.Value.ConnectionString);
        var database = builder.Database
            ?? throw new InvalidOperationException("В строке подключения не указан Database.");

        // Подключаемся к служебной БД postgres, чтобы проверить/создать нашу.
        builder.Database = "postgres";
        builder.Pooling = false;
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection);
        exists.Parameters.AddWithValue("name", database);
        if (await exists.ExecuteScalarAsync(cancellationToken) is not null)
        {
            return;
        }

        // Имя БД нельзя передать параметром — экранируем как идентификатор.
        await using var create = new NpgsqlCommand($"CREATE DATABASE {QuoteIdentifier(database)}", connection);
        try
        {
            await create.ExecuteNonQueryAsync(cancellationToken);
            logger.LogInformation("Создана база данных {Database}.", database);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateDatabase)
        {
            // Создана параллельно другим процессом.
        }
    }

    private static string LoadSchema()
    {
        using var stream = typeof(DatabaseInitializer).Assembly.GetManifestResourceStream(SchemaResource)
            ?? throw new InvalidOperationException($"Не найден ресурс {SchemaResource}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
