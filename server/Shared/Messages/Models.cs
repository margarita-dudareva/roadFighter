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

/// <summary>Коды достижений.</summary>
public static class AchievementCodes
{
    public const string FirstRace = "first_race";
    public const string FirstWin = "first_win";
    public const string Score1000 = "score_1000";
    public const string FirstFriend = "first_friend";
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
    long HostUserId)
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
    }

    public static RoomInfo Read(ref PayloadReader reader) =>
        new(
            reader.ReadInt32(),
            reader.ReadString(),
            (RoomStatus)reader.ReadByte(),
            reader.ReadByte(),
            reader.ReadByte(),
            reader.ReadBool(),
            reader.ReadInt64());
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

/// <param name="Finished">false — игрок не доехал до конца за отведённое время (DNF).</param>
public sealed record RaceResultEntry(long UserId, string Login, int Place, int Score, bool Finished, int CoinsEarned)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteInt32(Place);
        writer.WriteInt32(Score);
        writer.WriteBool(Finished);
        writer.WriteInt32(CoinsEarned);
    }

    public static RaceResultEntry Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadString(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBool(), reader.ReadInt32());
}
