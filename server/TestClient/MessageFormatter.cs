using System.Text;
using RoadFighter.Shared.Messages;

namespace RoadFighter.TestClient;

/// <summary>Человекочитаемый вывод сообщений: списки построчно, токены сокращены.</summary>
internal static class MessageFormatter
{
    public static string Format(IMessage message) => message switch
    {
        AuthSuccessMessage m => $"Вход выполнен: {m.Login} (id {m.UserId}), токен {Shorten(m.Token)}, " +
                                $"действует до {DateTimeOffset.FromUnixTimeMilliseconds(m.ExpiresAtUnixMs).ToLocalTime():HH:mm dd.MM}",
        ErrorMessage m => $"Ошибка {m.Code}: {m.Message}",
        AckMessage m => $"OK ({m.RequestType}): {m.Message}",
        ChatBroadcastMessage m => $"[чат] {m.SenderLogin}: {m.Text}",
        ProfileMessage m => FormatProfile(m),
        TopScoresMessage m => FormatList("Рекорды", m.Entries, e => $"{e.Rank,3}. {e.Login,-20} {e.Score,8}"),
        TrackRecordsMessage m => FormatList("Рекорды трасс", m.Records, e => $"{Tracks.Name(e.Track),-20} {e.Login,-16} {Tracks.FormatTime(e.RaceTimeMs)}"),
        FriendRequestListMessage m => FormatList("Заявки в друзья", m.Requests, r => $"{r.FromLogin} (id {r.FromUserId})"),
        FriendRequestMessage m => $"{m.Request.FromLogin} хочет с вами дружить (id {m.Request.FromUserId}): accept {m.Request.FromUserId} / decline {m.Request.FromUserId}",
        PlayerFoundMessage m => $"Найден: {m.Login} (id {m.UserId}), {(m.IsOnline ? "онлайн" : "офлайн")}{(m.IsFriend ? ", уже друг" : string.Empty)}",
        OnlinePlayersMessage m => FormatList("Игроки онлайн", m.Players, p => p.IsFriend ? $"{p.Login} (друг)" : p.Login),
        FriendListMessage m => FormatList("Друзья", m.Friends, FormatFriend),
        FriendUpdateMessage m => $"Друг: {FormatFriend(m.Friend)}",
        FriendRemovedMessage m => $"Больше не друзья: {m.Login}",
        RoomListMessage m => FormatList("Комнаты", m.Rooms, FormatRoom),
        RoomStateMessage m => $"Комната {FormatRoom(m.Room)}; игроки: " +
                              string.Join(", ", m.Players.Select(p => p.IsHost ? $"{p.Login} (хост)" : p.Login)),
        RoomLeftMessage m => $"Вы покинули комнату #{m.RoomId}: {m.Reason}",
        RoomInviteMessage m => $"{m.FromLogin} приглашает в комнату #{m.RoomId} «{m.RoomName}»",
        GameCountdownMessage m => $"Комната #{m.RoomId}: старт через {m.Seconds} с...",
        RaceStartedMessage m => $"Комната #{m.RoomId}: СТАРТ! [{Tracks.Name(m.Track)}, {m.TrackPieces} кусков] лимит {m.TimeLimitSeconds} с, seed {m.Seed}; " +
                                $"участники: {string.Join(", ", m.Participants.Select(p => p.IsBot ? $"{p.Login} (бот)" : p.Login))}. Ехать: drive [секунды]",
        RoomChatBroadcastMessage m => $"[комната #{m.RoomId}] {m.SenderLogin}: {m.Text}",
        RaceSnapshotMessage m => $"Заезд, {m.Tick / (float)Shared.Game.RaceRules.TickRate:F0} c: " +
                                 string.Join("; ", m.Racers.Select(r =>
                                     $"{r.UserId}: {r.State.Distance:F0} px, {r.State.Speed:F0} px/c, топливо {r.State.Fuel:F0}, ударов {r.State.Hits} {r.State.Flags}")),
        TrackTopMessage m => FormatList($"Топ трассы «{Tracks.Name(m.Track)}»", m.Entries, e => $"{e.Rank,3}. {e.Login,-20} {Tracks.FormatTime(e.RaceTimeMs)}"),
        RaceResultsMessage m => FormatList(
            $"Итоги гонки в комнате #{m.RoomId}",
            m.Results,
            r => $"{r.Place}. {r.Login,-20} {(r.Finished ? r.Score.ToString() : "сошёл"),8}  {(r.Finished ? Tracks.FormatTime(r.RaceTimeMs) : "—"),8}  +{r.CoinsEarned} монет"),
        AchievementUnlockedMessage m => $"Новое достижение: {m.Achievement.Code}!",
        _ => MaskTokens(message.ToString()!),
    };

    private static string FormatProfile(ProfileMessage m)
    {
        var text = new StringBuilder()
            .AppendLine($"Профиль {m.Login} (id {m.UserId})")
            .AppendLine($"    монеты: {m.Coins}, рекорд: {m.BestScore}, гонок: {m.RacesPlayed}, побед: {m.Wins}")
            .Append("    инвентарь: ")
            .AppendLine(string.Join(", ", m.Inventory.Select(i =>
                $"{i.Type}:{i.Code}{(i.Quantity != 1 ? $" ×{i.Quantity}" : string.Empty)}{(i.Equipped ? " ✓" : string.Empty)}")))
            .Append("    достижения: ")
            .Append(m.Achievements.Count == 0 ? "нет" : string.Join(", ", m.Achievements.Select(a => a.Code)));
        return text.ToString();
    }

    private static string FormatFriend(FriendInfo f) =>
        $"{f.Login} — {(f.IsOnline ? "онлайн" : "офлайн")}{(f.RoomId != 0 ? $", в комнате #{f.RoomId}" : string.Empty)}";

    private static string FormatRoom(RoomInfo r) =>
        $"#{r.RoomId} «{r.Name}» [{Tracks.Name(r.Track)}] {r.PlayerCount}/{r.MaxPlayers} {r.Status}{(r.IsPrivate ? " (приватная)" : string.Empty)}";

    private static string FormatList<T>(string title, IReadOnlyList<T> items, Func<T, string> format) =>
        items.Count == 0
            ? $"{title}: пусто"
            : $"{title}:{Environment.NewLine}" + string.Join(Environment.NewLine, items.Select(i => "    " + format(i)));

    private static string Shorten(string token) => token.Length > 8 ? token[..8] + "…" : token;

    /// <summary>«Token = длинная_строка» → «Token = abcdefgh…».</summary>
    private static string MaskTokens(string text)
    {
        const string marker = "Token = ";
        var start = text.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
        {
            return text;
        }

        start += marker.Length;
        var end = text.IndexOfAny([',', ' ', '}'], start);
        if (end < 0)
        {
            end = text.Length;
        }

        return string.Concat(text.AsSpan(0, start), Shorten(text[start..end]), text.AsSpan(end));
    }
}
