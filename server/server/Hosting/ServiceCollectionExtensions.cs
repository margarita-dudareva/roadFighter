using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Server.Handlers;
using RoadFighter.Server.Networking;
using RoadFighter.Server.Security;
using RoadFighter.Server.Services;
using RoadFighter.Server.Sessions;

namespace RoadFighter.Server.Hosting;

/// <summary>
/// Регистрация всех частей сервера в контейнере зависимостей: настройки, БД, сеть, сессии, игры, обработчики сообщений.
/// </summary>
internal static class ServiceCollectionExtensions
{
    /// <summary>
    /// Регистрирует все компоненты сервера. Настройки (<see cref="ServerOptions"/>, <see cref="DatabaseOptions"/>,
    /// <see cref="SecurityOptions"/>, <see cref="GameOptions"/>) настраивает вызывающий код.
    /// </summary>
    public static IServiceCollection AddRoadFighterServer(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(sp =>
            NpgsqlDataSource.Create(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString));

        // Данные
        services.AddSingleton<DatabaseInitializer>();
        services.AddSingleton<UserRepository>();
        services.AddSingleton<FriendRepository>();
        services.AddSingleton<ScoreRepository>();
        services.AddSingleton<AchievementRepository>();
        services.AddSingleton<InventoryRepository>();

        // Безопасность
        services.AddSingleton<ServerKeys>();
        services.AddSingleton<LoginProtector>();
        services.AddSingleton<PasswordHasher>();
        services.AddSingleton<TokenService>();

        // Сессии, сервисы, игры
        services.AddSingleton<SessionManager>();
        services.AddSingleton<PresenceService>();
        services.AddSingleton<AuthService>();
        services.AddSingleton<AchievementService>();
        services.AddSingleton<FriendService>();
        services.AddSingleton<IRaceResultsRecorder, RaceResultsService>();
        services.AddSingleton<GameManager>();

        // Обработчики сообщений
        services.AddSingleton<ConnectionHandler>();
        services.AddSingleton<AuthHandler>();
        services.AddSingleton<ProfileHandler>();
        services.AddSingleton<FriendsHandler>();
        services.AddSingleton<LobbyHandler>();
        services.AddSingleton<UdpGateway>();
        services.AddSingleton<IMessageHandler, MessageRouter>();

        services.AddSingleton<TcpServer>();
        return services;
    }
}
