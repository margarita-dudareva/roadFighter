using RoadFighter.Server.Data;
using RoadFighter.Server.Security;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Handlers;

/// <summary>Профиль, инвентарь, достижения и таблица рекордов.</summary>
internal sealed class ProfileHandler(
    ScoreRepository scores,
    InventoryRepository inventory,
    AchievementRepository achievements,
    LoginProtector loginProtector)
{
    private const int MaxTopScores = 100;

    public async ValueTask HandleGetProfileAsync(ClientSession session, AuthenticatedUser user, CancellationToken cancellationToken)
    {
        var stats = await scores.GetStatsAsync(user.UserId, cancellationToken);
        var items = await inventory.ListAsync(user.UserId, cancellationToken);
        session.SetSkin(user, CarSkins.EquippedNumber(items));
        var unlocked = await achievements.ListAsync(user.UserId, cancellationToken);
        var coins = items.Where(i => i.Type == ItemType.Coins).Sum(i => i.Quantity);

        session.Send(new ProfileMessage(
            user.UserId,
            user.Login,
            coins,
            stats.BestScore,
            stats.RacesPlayed,
            stats.Wins,
            items,
            unlocked));
    }

    public async ValueTask HandleSelectSkinAsync(ClientSession session, AuthenticatedUser user, SelectSkinMessage message,
        CancellationToken cancellationToken)
    {
        var number = message.SkinNumber;
        if (!CarSkins.IsValid(number))
        {
            session.Send(new SkinSelectionResultMessage(number, false, "Такого скина нет."));
            return;
        }

        if (!await inventory.SelectSkinAsync(user.UserId, number, cancellationToken))
        {
            session.Send(new SkinSelectionResultMessage(number, false, "Недостаточно монет."));
            await HandleGetProfileAsync(session, user, cancellationToken);
            return;
        }

        await HandleGetProfileAsync(session, user, cancellationToken);
        session.Send(new SkinSelectionResultMessage(number, true, "Скин выбран."));
    }

    public async ValueTask HandleGetTrackRecordsAsync(ClientSession session, CancellationToken cancellationToken)
    {
        var records = await scores.GetTrackRecordsAsync(cancellationToken);
        session.Send(new TrackRecordsMessage(records
            .Select(r => new TrackRecordEntry(
                r.Track,
                r.UserId,
                loginProtector.Decrypt(r.LoginEncrypted),
                r.RaceTimeMs,
                new DateTimeOffset(r.AchievedAt, TimeSpan.Zero).ToUnixTimeMilliseconds()))
            .ToList()));
    }

    public async ValueTask HandleGetTrackTopAsync(ClientSession session, GetTrackTopMessage message, CancellationToken cancellationToken)
    {
        if (!Tracks.IsValid(message.Track))
        {
            session.Send(new ErrorMessage(Shared.Protocol.ErrorCode.InvalidRoomSettings, "Трасса от 1 до 6."));
            return;
        }

        var count = Math.Clamp(message.Count, 1, MaxTopScores);
        var top = await scores.GetTrackTopAsync(message.Track, count, cancellationToken);
        session.Send(new TrackTopMessage(message.Track, top
            .Select((r, i) => new TrackTopEntry(
                i + 1,
                r.UserId,
                loginProtector.Decrypt(r.LoginEncrypted),
                r.RaceTimeMs,
                new DateTimeOffset(r.AchievedAt, TimeSpan.Zero).ToUnixTimeMilliseconds()))
            .ToList()));
    }

    public async ValueTask HandleGetTopScoresAsync(ClientSession session, GetTopScoresMessage message, CancellationToken cancellationToken)
    {
        var count = Math.Clamp(message.Count, 1, MaxTopScores);
        var top = await scores.GetTopAsync(count, cancellationToken);
        var entries = top
            .Select((r, i) => new ScoreEntry(
                i + 1,
                r.UserId,
                loginProtector.Decrypt(r.LoginEncrypted),
                r.Score,
                new DateTimeOffset(r.AchievedAt, TimeSpan.Zero).ToUnixTimeMilliseconds()))
            .ToList();

        session.Send(new TopScoresMessage(entries));
    }
}
