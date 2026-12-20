using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Server.Hosting;
using RoadFighter.Server.Networking;
using RoadFighter.Server.Security;

namespace RoadFighter.Server.Tests.Infrastructure;

/// <summary>
/// Сервер для интеграционных тестов: свободный порт, короткие таймауты и отдельная временная
/// БД PostgreSQL на каждый тест (удаляется в <see cref="DisposeAsync"/>).
/// Сервер PostgreSQL берётся из переменной ROADFIGHTER_TEST_DB, по умолчанию — локальный.
/// </summary>
internal sealed class TestServer : IAsyncDisposable
{
    private const string DefaultAdminConnectionString = "Host=localhost;Port=5432;Database=postgres";

    private readonly ServiceProvider _services;
    private readonly string _adminConnectionString;
    private readonly string _databaseName;

    private TestServer(ServiceProvider services, string adminConnectionString, string databaseName, string connectionString)
    {
        _services = services;
        _adminConnectionString = adminConnectionString;
        _databaseName = databaseName;
        ConnectionString = connectionString;
        Server = services.GetRequiredService<TcpServer>();
    }

    public TcpServer Server { get; }

    public IServiceProvider Services => _services;

    /// <summary>Строка подключения к БД этого теста (для проверок «что лежит в таблицах»).</summary>
    public string ConnectionString { get; }

    public IPEndPoint LocalEndPoint => Server.LocalEndPoint;

    public int ConnectedClients => Server.ConnectedClients;

    public static async Task<TestServer> StartAsync(
        Action<ServerOptions>? configureServer = null,
        Action<GameOptions>? configureGame = null)
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("ROADFIGHTER_TEST_DB") ?? DefaultAdminConnectionString;
        var databaseName = $"rf_test_{Guid.NewGuid():N}";
        var connectionString = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = databaseName }.ConnectionString;

        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<ServerOptions>(o =>
        {
            o.BindAddress = "127.0.0.1";
            o.Port = 0;
            o.HeartbeatInterval = TimeSpan.FromMilliseconds(100);
            o.ClientTimeout = TimeSpan.FromMilliseconds(600);
            o.HandshakeTimeout = TimeSpan.FromMilliseconds(600);
            o.DisconnectDrainTimeout = TimeSpan.FromMilliseconds(500);
            configureServer?.Invoke(o);
        });
        services.Configure<DatabaseOptions>(o => o.ConnectionString = connectionString);
        services.Configure<SecurityOptions>(o =>
        {
            o.EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            o.LoginHashKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            o.PasswordIterations = 1_000; // в тестах важна скорость, а не стойкость
        });
        services.Configure<GameOptions>(o =>
        {
            // Тик 10 мс при шаге симуляции 1/30 с — заезд идёт в ~3 раза быстрее реального времени,
            // а короткая трасса (3 куска) проезжается за ~4 с симуляции, то есть за пару секунд теста.
            o.TickInterval = TimeSpan.FromMilliseconds(10);
            o.CountdownDuration = TimeSpan.FromMilliseconds(100);
            o.RaceTimeLimit = TimeSpan.FromSeconds(15);
            o.TrackPieces = 3;
            o.QuickMatchBotDelay = Timeout.InfiniteTimeSpan; // в тестах быстрого поиска бот не нужен, кроме специального
            // Финиш бота заканчивает заезд, а тестам с ботом обычно нужен финиш игрока — бот в тестах медленный.
            o.BotSpeedFactor = 0.3f;
            configureGame?.Invoke(o);
        });
        services.AddRoadFighterServer();

        var provider = services.BuildServiceProvider();
        await provider.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);

        var host = new TestServer(provider, adminConnectionString, databaseName, connectionString);
        host.Server.Start();
        return host;
    }

    public Task StopAsync() => Server.StopAsync();

    public async Task WaitForClientsAsync(int expected, TimeSpan? timeout = null)
    {
        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(5));
        while (ConnectedClients != expected)
        {
            if (cts.IsCancellationRequested)
            {
                Assert.Fail($"Ожидалось {expected} клиентов, на сервере {ConnectedClients}.");
            }

            await Task.Delay(20, CancellationToken.None);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Server.StopAsync();
        await _services.DisposeAsync();

        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await drop.ExecuteNonQueryAsync();
    }
}
