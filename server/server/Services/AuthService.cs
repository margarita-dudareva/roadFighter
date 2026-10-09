using Microsoft.Extensions.Options;
using RoadFighter.Server.Common;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Server.Security;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Services;

internal sealed record UserIdentity(long UserId, string Login);

/// <summary>Регистрация и проверка логина/пароля. В БД не попадают ни открытый пароль, ни открытый логин.</summary>
internal sealed class AuthService(
    UserRepository users,
    LoginProtector loginProtector,
    PasswordHasher passwordHasher,
    IOptions<GameOptions> gameOptions)
{
    public async Task<Result<UserIdentity>> RegisterAsync(string login, string password, CancellationToken cancellationToken)
    {
        login = login.Trim();
        if ((ValidateLogin(login) ?? ValidatePassword(password)) is { } error)
        {
            return error;
        }

        var userId = await users.CreateAsync(
            loginProtector.ComputeLookupHash(login),
            loginProtector.Encrypt(login),
            passwordHasher.Hash(password),
            StarterItems(),
            cancellationToken);

        return userId is { } id
            ? Result<UserIdentity>.Ok(new UserIdentity(id, login))
            : Result<UserIdentity>.Fail(ErrorCode.LoginTaken, "Этот логин уже занят.");
    }

    public async Task<Result<UserIdentity>> LoginAsync(string login, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByLoginHashAsync(loginProtector.ComputeLookupHash(login), cancellationToken);
        if (user is null)
        {
            passwordHasher.SimulateVerify(password);
            return InvalidCredentials();
        }

        if (!passwordHasher.Verify(password, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
        {
            return InvalidCredentials();
        }

        await users.TouchLastLoginAsync(user.Id, cancellationToken);
        return Result<UserIdentity>.Ok(new UserIdentity(user.Id, loginProtector.Decrypt(user.LoginEncrypted)));
    }

    // Одинаковый ответ для «нет такого логина» и «неверный пароль» — нельзя перебором узнать логины.
    private static Result<UserIdentity> InvalidCredentials() =>
        Result<UserIdentity>.Fail(ErrorCode.InvalidCredentials, "Неверный логин или пароль.");

    private static OperationError? ValidateLogin(string login) =>
        login.Length is >= ProtocolConstants.MinLoginLength and <= ProtocolConstants.MaxLoginLength && login.All(IsAllowedLoginChar)
            ? null
            : new OperationError(
                ErrorCode.InvalidLogin,
                $"Логин: {ProtocolConstants.MinLoginLength}–{ProtocolConstants.MaxLoginLength} символов, буквы, цифры, «_», «.», «-».");

    private static OperationError? ValidatePassword(string password) =>
        password.Length is >= ProtocolConstants.MinPasswordLength and <= ProtocolConstants.MaxPasswordLength
            ? null
            : new OperationError(
                ErrorCode.WeakPassword,
                $"Пароль: от {ProtocolConstants.MinPasswordLength} до {ProtocolConstants.MaxPasswordLength} символов.");

    private StarterItem[] StarterItems() =>
    [
        new(ItemType.Coins, ItemCodes.Coins, gameOptions.Value.StarterCoins, Equipped: false),
        new(ItemType.Car, ItemCodes.StarterCar, 1, Equipped: true),
        new(ItemType.Skin, ItemCodes.StarterSkin, 1, Equipped: true),
    ];

    // Буквы (любого алфавита), цифры, «_», «.», «-».
    private static bool IsAllowedLoginChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '.' or '-';
}
