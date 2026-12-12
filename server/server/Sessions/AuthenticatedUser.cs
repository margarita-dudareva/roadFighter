namespace RoadFighter.Server.Sessions;

/// <summary>Пользователь, вошедший через данное соединение, и выданный ему токен.</summary>
internal sealed record AuthenticatedUser(long UserId, string Login, string Token, DateTimeOffset ExpiresAt, byte SkinNumber);
