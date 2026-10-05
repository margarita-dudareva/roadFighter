using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RoadFighter.Server;
using RoadFighter.Server.Hosting;

// Настройки: appsettings.json → переменные окружения (RF_Server__Port=...) → аргументы (--Server:Port=7777).
var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddEnvironmentVariables(prefix: "RF_");

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o =>
{
    o.SingleLine = true;
    o.TimestampFormat = "HH:mm:ss.fff ";
});

builder.Services
    .AddOptions<ServerOptions>()
    .Bind(builder.Configuration.GetSection(ServerOptions.SectionName))
    .Validate(o =>
    {
        o.Validate();
        return true;
    })
    .ValidateOnStart();

builder.Services.AddHostedService<TcpServerHostedService>();

await builder.Build().RunAsync();
