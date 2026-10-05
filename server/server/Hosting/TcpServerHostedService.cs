using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoadFighter.Server.Networking;

namespace RoadFighter.Server.Hosting;

/// <summary>Связывает жизненный цикл <see cref="TcpServer"/> с Generic Host (старт, Ctrl+C, SIGTERM).</summary>
internal sealed class TcpServerHostedService(IOptions<ServerOptions> options, ILoggerFactory loggerFactory)
    : IHostedService, IAsyncDisposable
{
    private readonly TcpServer _server = new(options.Value, loggerFactory);

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _server.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => _server.StopAsync();

    public ValueTask DisposeAsync() => _server.DisposeAsync();
}
