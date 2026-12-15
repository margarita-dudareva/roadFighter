using RoadFighter.Shared.Game;

namespace RoadFighter.Server.Sessions;

/// <summary>
/// Пользователь, вошедший через данное соединение, и выданный ему токен. Скин и улучшения машины — копия из инвентаря:
/// по ним сервер собирает машину игрока на старте заезда, не обращаясь к БД под замком комнаты.
/// </summary>
internal sealed record AuthenticatedUser(long UserId, string Login, string Token, DateTimeOffset ExpiresAt, byte SkinNumber,
    UpgradeLevels Upgrades = default);
