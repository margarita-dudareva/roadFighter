using RoadFighter.Server.Common;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Server.Security;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Services;

/// <summary>Друзья: добавление по логину, онлайн-статус, приглашения в комнату.</summary>
internal sealed class FriendService(
    FriendRepository friends,
    UserRepository users,
    LoginProtector loginProtector,
    PresenceService presence,
    GameManager games,
    AchievementService achievements)
{
    public async Task<Result<FriendInfo>> AddAsync(AuthenticatedUser user, string login, CancellationToken cancellationToken)
    {
        var target = await FindUserAsync(login, cancellationToken);
        if (target.Error is not null)
        {
            return target.Error;
        }

        var (targetId, targetLogin) = target.Value!;
        if (targetId == user.UserId)
        {
            return Result<FriendInfo>.Fail(ErrorCode.CannotAddSelf, "Нельзя добавить в друзья самого себя.");
        }

        if (!await friends.AddAsync(user.UserId, targetId, cancellationToken))
        {
            return Result<FriendInfo>.Fail(ErrorCode.AlreadyFriends, $"{targetLogin} уже у вас в друзьях.");
        }

        // Дружба взаимная — сообщаем второй стороне, если она онлайн.
        presence.Find(targetId)?.Send(new FriendUpdateMessage(Describe(user.UserId, user.Login)));
        return Result<FriendInfo>.Ok(Describe(targetId, targetLogin));
    }

    /// <summary>Достижение «первый друг» обоим. Вызывается после ответа на запрос.</summary>
    public async Task GrantFriendshipAchievementsAsync(long userId, long friendId, CancellationToken cancellationToken)
    {
        await achievements.UnlockAsync(userId, AchievementCodes.FirstFriend, cancellationToken);
        await achievements.UnlockAsync(friendId, AchievementCodes.FirstFriend, cancellationToken);
    }

    public async Task<Result<UserIdentity>> RemoveAsync(AuthenticatedUser user, string login, CancellationToken cancellationToken)
    {
        var target = await FindUserAsync(login, cancellationToken);
        if (target.Error is not null)
        {
            return target;
        }

        var friend = target.Value!;
        if (!await friends.RemoveAsync(user.UserId, friend.UserId, cancellationToken))
        {
            return Result<UserIdentity>.Fail(ErrorCode.NotFriends, $"{friend.Login} не у вас в друзьях.");
        }

        presence.Find(friend.UserId)?.Send(new FriendRemovedMessage(user.UserId, user.Login));
        return target;
    }

    public async Task<IReadOnlyList<FriendInfo>> ListAsync(long userId, CancellationToken cancellationToken)
    {
        var records = await friends.ListAsync(userId, cancellationToken);
        return records.Select(r => Describe(r.UserId, loginProtector.Decrypt(r.LoginEncrypted))).ToList();
    }

    /// <summary>Поиск по нику, а если такого ника нет и запрос — число, то по id.</summary>
    public async Task<Result<PlayerFoundMessage>> FindPlayerAsync(AuthenticatedUser user, string query, CancellationToken cancellationToken)
    {
        query = query.Trim();
        var target = query.Length == 0
            ? Result<UserIdentity>.Fail(ErrorCode.UserNotFound, "Введите ник или id игрока.")
            : await FindUserAsync(query, cancellationToken);

        if (target.Error is not null && long.TryParse(query, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id))
        {
            var record = await users.FindByIdAsync(id, cancellationToken);
            if (record is not null)
            {
                target = Result<UserIdentity>.Ok(new UserIdentity(record.Id, loginProtector.Decrypt(record.LoginEncrypted)));
            }
        }

        if (target.Error is { } error)
        {
            return error;
        }

        var (targetId, targetLogin) = target.Value!;
        if (targetId == user.UserId)
        {
            return Result<PlayerFoundMessage>.Fail(ErrorCode.CannotAddSelf, "Это вы :)");
        }

        return Result<PlayerFoundMessage>.Ok(new PlayerFoundMessage(
            targetId,
            targetLogin,
            await friends.AreFriendsAsync(user.UserId, targetId, cancellationToken),
            presence.IsOnline(targetId)));
    }

    /// <summary>Все, кто сейчас онлайн, кроме самого пользователя; с отметкой, кто уже друг.</summary>
    public async Task<IReadOnlyList<OnlinePlayerInfo>> ListOnlinePlayersAsync(long userId, CancellationToken cancellationToken)
    {
        var friendIds = (await friends.ListAsync(userId, cancellationToken)).Select(f => f.UserId).ToHashSet();
        return presence.OnlineUsers()
            .Where(u => u.UserId != userId)
            .OrderBy(u => u.Login, StringComparer.CurrentCultureIgnoreCase)
            .Select(u => new OnlinePlayerInfo(u.UserId, u.Login, friendIds.Contains(u.UserId)))
            .ToList();
    }

    /// <summary>Рассылает онлайн-друзьям пользователя его текущий статус (вошёл / вышел).</summary>
    public async Task NotifyStatusChangedAsync(long userId, string login, CancellationToken cancellationToken)
    {
        var update = new FriendUpdateMessage(Describe(userId, login));
        foreach (var friend in await friends.ListAsync(userId, cancellationToken))
        {
            presence.Find(friend.UserId)?.Send(update);
        }
    }

    /// <summary>Приглашение друга в текущую комнату пользователя. Даёт другу доступ даже в приватную комнату.</summary>
    public async Task<OperationError?> InviteToRoomAsync(AuthenticatedUser user, string friendLogin, CancellationToken cancellationToken)
    {
        var room = games.GetRoomOf(user.UserId);
        if (room is null)
        {
            return new OperationError(ErrorCode.NotInRoom, "Сначала создайте комнату или войдите в неё.");
        }

        var target = await FindUserAsync(friendLogin, cancellationToken);
        if (target.Error is not null)
        {
            return target.Error;
        }

        var friend = target.Value!;
        if (!await friends.AreFriendsAsync(user.UserId, friend.UserId, cancellationToken))
        {
            return new OperationError(ErrorCode.NotFriends, "Приглашать можно только друзей.");
        }

        if (presence.Find(friend.UserId) is not { } friendSession)
        {
            return new OperationError(ErrorCode.FriendOffline, $"{friend.Login} сейчас не в сети.");
        }

        room.Invite(friend.UserId);
        friendSession.Send(new RoomInviteMessage(room.Id, room.Name, user.UserId, user.Login));
        return null;
    }

    private FriendInfo Describe(long userId, string login) =>
        new(userId, login, presence.IsOnline(userId), games.GetRoomOf(userId)?.Id ?? 0);

    private async Task<Result<UserIdentity>> FindUserAsync(string login, CancellationToken cancellationToken)
    {
        var record = await users.FindByLoginHashAsync(loginProtector.ComputeLookupHash(login), cancellationToken);
        return record is null
            ? Result<UserIdentity>.Fail(ErrorCode.UserNotFound, $"Пользователь «{login.Trim()}» не найден.")
            : Result<UserIdentity>.Ok(new UserIdentity(record.Id, loginProtector.Decrypt(record.LoginEncrypted)));
    }
}
