using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RoadFighter.Server;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Server.Hosting;
using RoadFighter.Server.Security;

// Настройки (по возрастанию приоритета): appsettings.json → переменные окружения
// (RF_Database__ConnectionString=...) → аргументы командной строки (--Server:Port=7777).
// appsettings.json ищем рядом с программой, а не в текущей папке: готовую сборку запускают откуда угодно.
var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Configuration.AddEnvironmentVariables(prefix: "RF_");
builder.Configuration.AddCommandLine(args);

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

builder.Services
    .AddOptions<GameOptions>()
    .Bind(builder.Configuration.GetSection(GameOptions.SectionName))
    .Validate(o =>
    {
        o.Validate();
        return true;
    })
    .ValidateOnStart();

builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.SectionName));
builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection(SecurityOptions.SectionName));

builder.Services.AddRoadFighterServer();
builder.Services.AddHostedService<TcpServerHostedService>();

await builder.Build().RunAsync();
