using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>Тип предмета инвентаря.</summary>
public enum ItemType : byte
{
    Coins = 1,
    Upgrade = 2,
    Skin = 3,
    Car = 4,
}

/// <summary>Состояние игровой комнаты.</summary>
public enum RoomStatus : byte
{
    Waiting = 0,
    Countdown = 1,
    Racing = 2,
}

/// <summary>Коды предметов, известные и серверу, и клиенту.</summary>
public static class ItemCodes
{
    public const string Coins = "coins";
    public const string StarterCar = "classic";
    public const string StarterSkin = "default";
}

/// <summary>
/// Коллекция болидов: на каждой трассе с финишем свой болид (в погоне «Сельской местности» болида нет).
/// Пойманный болид хранится в инвентаре как предмет типа <see cref="ItemType.Car"/> с кодом <c>bolide_&lt;номер трассы&gt;</c>.
/// </summary>
public static class BolideCollection
{
    public const string CodePrefix = "bolide_";

    /// <summary>Трассы, на которых бывает болид.</summary>
    public static IReadOnlyList<Track> Tracks { get; } = Messages.Tracks.All.Where(t => t != Track.Countryside).ToArray();
    public static int Total => Tracks.Count;

    public static string CodeFor(Track track) => CodePrefix + ((byte)track).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Трассы, болиды которых есть у игрока.</summary>
    public static IReadOnlySet<Track> Collected(IEnumerable<InventoryItemInfo> items) =>
        items.Where(i => i.Type == ItemType.Car && i.Quantity > 0)
            .SelectMany(i => Tracks.Where(t => CodeFor(t) == i.Code))
            .ToHashSet();
}

/// <summary>Коды достижений.</summary>
public static class AchievementCodes
{
    public const int RewardCoins = 3000;
    public const string FirstRace = "first_race";
    public const string FirstWin = "first_win";
    public const string Score1000 = "score_1000";
    public const string FirstFriend = "first_friend";
    public const string NoTrafficHits = "no_traffic_hits";
    public const string NoSkids = "no_skids";
    public const string AllRaceCoins = "all_race_coins";
    public const string AllTracksFinished = "all_tracks_finished";
    public const string AllBolides = "all_bolides";

    public static IReadOnlyList<(int Seconds, string Code)> CleanDrivingMilestones { get; } =
        Array.AsReadOnly<(int, string)>([(10, "clean_driving_10"), (30, "clean_driving_30"),
            (60, "clean_driving_60"), (90, "clean_driving_90")]);
}

public sealed record InventoryItemInfo(ItemType Type, string Code, int Quantity, bool Equipped)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteByte((byte)Type);
        writer.WriteString(Code);
        writer.WriteInt32(Quantity);
        writer.WriteBool(Equipped);
    }

    public static InventoryItemInfo Read(ref PayloadReader reader) =>
        new((ItemType)reader.ReadByte(), reader.ReadString(), reader.ReadInt32(), reader.ReadBool());
}

public sealed record AchievementInfo(string Code, long UnlockedAtUnixMs)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Code);
        writer.WriteInt64(UnlockedAtUnixMs);
    }

    public static AchievementInfo Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadInt64());
}

public sealed record ScoreEntry(int Rank, long UserId, string Login, int Score, long AchievedAtUnixMs)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(Rank);
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteInt32(Score);
        writer.WriteInt64(AchievedAtUnixMs);
    }

    public static ScoreEntry Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt64(), reader.ReadString(), reader.ReadInt32(), reader.ReadInt64());
}

/// <param name="RoomId">Комната, в которой сейчас друг (0 — не в комнате).</param>
public sealed record FriendInfo(long UserId, string Login, bool IsOnline, int RoomId)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteBool(IsOnline);
        writer.WriteInt32(RoomId);
    }

    public static FriendInfo Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadString(), reader.ReadBool(), reader.ReadInt32());
}

public sealed record RoomInfo(
    int RoomId,
    string Name,
    RoomStatus Status,
    byte PlayerCount,
    byte MaxPlayers,
    bool IsPrivate,
    long HostUserId,
    Track Track = Track.Suburbs)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteString(Name);
        writer.WriteByte((byte)Status);
        writer.WriteByte(PlayerCount);
        writer.WriteByte(MaxPlayers);
        writer.WriteBool(IsPrivate);
        writer.WriteInt64(HostUserId);
        writer.WriteByte((byte)Track);
    }

    public static RoomInfo Read(ref PayloadReader reader) =>
        new(
            reader.ReadInt32(),
            reader.ReadString(),
            (RoomStatus)reader.ReadByte(),
            reader.ReadByte(),
            reader.ReadByte(),
            reader.ReadBool(),
            reader.ReadInt64(),
            (Track)reader.ReadByte());
}

public sealed record RoomPlayerInfo(long UserId, string Login, bool IsHost)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteBool(IsHost);
    }

    public static RoomPlayerInfo Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadString(), reader.ReadBool());
}

/// <summary>Шесть трасс игры. Значения совпадают с папками в assets/categories/road.</summary>
public enum Track : byte
{
    Suburbs = 1,
    Forest = 2,
    Bridge = 3,
    Beach = 4,
    Mountain = 5,
    Countryside = 6,
}

/// <summary>
/// Справочник трасс: номера 1–6, русские названия и формат времени заезда (м:сс:сс).
/// </summary>
public static class Tracks
{
    public static bool IsValid(Track track) => track is >= Track.Suburbs and <= Track.Countryside;

    public static IEnumerable<Track> All => Enum.GetValues<Track>();

    /// <summary>Сколько разных трасс нужно пройти до финиша, чтобы открылась «Сельская местность».</summary>
    public const int CountrysideUnlockTracks = 5;

    /// <summary>Сколько трасс ещё осталось пройти до открытия «Сельской местности» (0 — открыта).</summary>
    public static int TracksLeftToUnlock(IEnumerable<Track> finished) =>
        Math.Max(0, CountrysideUnlockTracks - finished.Where(t => IsValid(t) && t != Track.Countryside).Distinct().Count());

    /// <summary>Открыта ли трасса игроку, прошедшему трассы <paramref name="finished"/>. Закрыта только «Сельская местность».</summary>
    public static bool IsUnlocked(Track track, IEnumerable<Track> finished) =>
        track != Track.Countryside || TracksLeftToUnlock(finished) == 0;

    public static string Name(Track track) => track switch
    {
        Track.Suburbs => "Пригород",
        Track.Forest => "Лес",
        Track.Bridge => "Мост",
        Track.Beach => "Пляж",
        Track.Mountain => "Горная дорога",
        Track.Countryside => "Сельская местность",
        _ => $"Трасса {(byte)track}",
    };

    /// <summary>Время заезда как «минуты:секунды:сотые», например <c>1:01:01</c>.</summary>
    public static string FormatTime(int milliseconds)
    {
        var total = Math.Max(milliseconds, 0);
        return $"{total / 60000}:{total / 1000 % 60:00}:{total % 1000 / 10:00}";
    }
}

/// <summary>Рекорд трассы: самый быстрый заезд за всё время.</summary>
/// <param name="RaceTimeMs">Время заезда в миллисекундах (измеряет сервер от старта гонки до финиша).</param>
public sealed record TrackRecordEntry(Track Track, long UserId, string Login, int RaceTimeMs, long AchievedAtUnixMs)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteByte((byte)Track);
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteInt32(RaceTimeMs);
        writer.WriteInt64(AchievedAtUnixMs);
    }

    public static TrackRecordEntry Read(ref PayloadReader reader) =>
        new((Track)reader.ReadByte(), reader.ReadInt64(), reader.ReadString(), reader.ReadInt32(), reader.ReadInt64());
}

/// <summary>Строка топа трассы: место, игрок и его лучшее время на этой трассе.</summary>
public sealed record TrackTopEntry(int Rank, long UserId, string Login, int RaceTimeMs, long AchievedAtUnixMs)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(Rank);
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteInt32(RaceTimeMs);
        writer.WriteInt64(AchievedAtUnixMs);
    }

    public static TrackTopEntry Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt64(), reader.ReadString(), reader.ReadInt32(), reader.ReadInt64());
}

/// <summary>Заявка в друзья: от кого она пришла.</summary>
public sealed record FriendRequestInfo(long FromUserId, string FromLogin)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(FromUserId);
        writer.WriteString(FromLogin);
    }

    public static FriendRequestInfo Read(ref PayloadReader reader) => new(reader.ReadInt64(), reader.ReadString());
}

/// <summary>Игрок, который сейчас онлайн. <paramref name="IsFriend"/> — он уже в друзьях у запросившего.</summary>
public sealed record OnlinePlayerInfo(long UserId, string Login, bool IsFriend)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteBool(IsFriend);
    }

    public static OnlinePlayerInfo Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadString(), reader.ReadBool());
}

/// <param name="Finished">false — игрок не доехал до конца за отведённое время (DNF).</param>
/// <param name="CoinsEarned">Всего монет на счёт за заезд: подобранные на трассе (с вычетом штрафов) и приз за болид.</param>
/// <param name="CoinsCollected">Монет довезено до финиша: подобранные на трассе минус штраф за прохожих, козлов и доски (с v13); из <paramref name="CoinsTotal"/>.</param>
/// <param name="BolideCaught">Игрок поймал болид этого заезда.</param>
public sealed record RaceResultEntry(long UserId, string Login, int Place, int Score, bool Finished, int CoinsEarned, int RaceTimeMs = 0,
    int CoinsCollected = 0, int CoinsTotal = 0, bool BolideCaught = false)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteInt32(Place);
        writer.WriteInt32(Score);
        writer.WriteBool(Finished);
        writer.WriteInt32(CoinsEarned);
        writer.WriteInt32(RaceTimeMs);
        writer.WriteUInt16((ushort)Math.Clamp(CoinsCollected, 0, ushort.MaxValue));
        writer.WriteUInt16((ushort)Math.Clamp(CoinsTotal, 0, ushort.MaxValue));
        writer.WriteBool(BolideCaught);
    }

    public static RaceResultEntry Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadString(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBool(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadBool());
}
