using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoadFighter.Server.Common;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Server.Security;
using RoadFighter.Server.Services;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Handlers;

/// <summary>Регистрация, вход, выход и уборка за пользователем при отключении.</summary>
internal sealed class AuthHandler(
    AuthService auth,
    TokenService tokens,
    PresenceService presence,
    FriendService friends,
    GameManager games,
    InventoryRepository inventory,
    IOptions<SecurityOptions> options,
    ILogger<AuthHandler> logger)
{
    public async ValueTask HandleRegisterAsync(ClientSession session, RegisterMessage message, CancellationToken cancellationToken)
    {
        if (RejectIfSignedIn(session))
        {
            return;
        }

        var result = await auth.RegisterAsync(message.Login, message.Password, cancellationToken);
        if (result.Error is { } error)
        {
            session.Send(error.ToMessage());
            return;
        }

        logger.LogInformation("Зарегистрирован пользователь #{UserId} '{Login}'.", result.Value!.UserId, result.Value.Login);
        await SignInAsync(session, result.Value, cancellationToken);
    }

    public async ValueTask HandleLoginAsync(ClientSession session, LoginMessage message, CancellationToken cancellationToken)
    {
        if (RejectIfSignedIn(session))
        {
            return;
        }

        var result = await auth.LoginAsync(message.Login, message.Password, cancellationToken);
        if (result.Error is { } error)
        {
            var attempts = session.RegisterFailedLogin();
            if (attempts >= options.Value.MaxFailedLoginAttempts)
            {
                logger.LogWarning("Клиент {Session}: {Attempts} неудачных попыток входа, отключаем.", session, attempts);
                session.Disconnect(
                    "слишком много неудачных попыток входа",
                    new ErrorMessage(ErrorCode.TooManyAttempts, "Слишком много неудачных попыток входа."));
                return;
            }

            session.Send(error.ToMessage());
            return;
        }

        await SignInAsync(session, result.Value!, cancellationToken);
    }

    public async ValueTask HandleLogoutAsync(ClientSession session)
    {
        if (session.SignOut() is { } user)
        {
            await CleanUpAsync(session, user);
        }

        session.Send(new AckMessage(PacketType.Logout, "Вы вышли из аккаунта."));
    }

    public async ValueTask OnSessionClosedAsync(ClientSession session)
    {
        if (session.SignOut() is { } user)
        {
            await CleanUpAsync(session, user);
        }
    }

    private async Task SignInAsync(ClientSession session, UserIdentity identity, CancellationToken cancellationToken)
    {
        var items = await inventory.ListAsync(identity.UserId, cancellationToken);
        var (token, expiresAt) = tokens.Issue(identity.UserId);
        var user = new AuthenticatedUser(identity.UserId, identity.Login, token, expiresAt,
            CarSkins.EquippedNumber(items), CarUpgrades.LevelsFrom(items));
        session.SignIn(user);

        // Один пользователь — одно соединение: старое закрываем.
        var previous = presence.SetOnline(user.UserId, session);
        previous?.Disconnect("вход с другого устройства", new DisconnectMessage("Выполнен вход с другого устройства."));

        session.Send(new AuthSuccessMessage(token, user.UserId, user.Login, expiresAt.ToUnixTimeMilliseconds()));
        logger.LogInformation("Клиент {Session} вошёл как #{UserId}.", session, user.UserId);

        if (previous is null)
        {
            await friends.NotifyStatusChangedAsync(user.UserId, user.Login, cancellationToken);
        }
    }

    /// <summary>Пользователь вышел или отключился: токен, комната, онлайн-статус.</summary>
    private async Task CleanUpAsync(ClientSession session, AuthenticatedUser user)
    {
        tokens.Revoke(user.Token);
        games.OnPlayerLeft(new RoomPlayer(user.UserId, user.Login, session));

        // Если пользователь уже вошёл с другого соединения — для друзей он по-прежнему онлайн.
        if (presence.SetOffline(user.UserId, session))
        {
            await friends.NotifyStatusChangedAsync(user.UserId, user.Login, CancellationToken.None);
        }
    }

    private static bool RejectIfSignedIn(ClientSession session)
    {
        if (session.User is null)
        {
            return false;
        }

        session.Send(new OperationError(ErrorCode.AlreadyAuthenticated, "Вы уже вошли — сначала выполните Logout.").ToMessage());
        return true;
    }
}
