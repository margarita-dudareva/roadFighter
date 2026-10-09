using Microsoft.Extensions.Hosting;
using RoadFighter.Server.Data;
using RoadFighter.Server.Networking;

namespace RoadFighter.Server.Hosting;

/// <summary>
/// Связывает жизненный цикл сервера с Generic Host: при старте создаёт схему БД и открывает порт,
/// при остановке (Ctrl+C, SIGTERM) корректно отключает клиентов.
/// </summary>
internal sealed class TcpServerHostedService(DatabaseInitializer database, TcpServer server) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await database.InitializeAsync(cancellationToken);
        server.Start();
    }

    public Task StopAsync(CancellationToken cancellationToken) => server.StopAsync();
}
