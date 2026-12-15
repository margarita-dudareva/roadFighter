using RoadFighter.Shared.Game;
using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C→S. Запрос своего профиля.</summary>
public sealed record GetProfileMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.GetProfile;

    public void Write(PayloadWriter writer) => writer.WriteString(Token);

    public static GetProfileMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>C→S. Выбор своего скина или покупка и выбор нового.</summary>
public sealed record SelectSkinMessage(string Token, byte SkinNumber) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.SelectSkin;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteByte(SkinNumber);
    }

    public static SelectSkinMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadByte());
}

/// <summary>C→S. Купить следующий уровень улучшения машины. Цену и уровень проверяет сервер.</summary>
public sealed record BuyUpgradeMessage(string Token, UpgradeKind Kind) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.BuyUpgrade;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteByte((byte)Kind);
    }

    public static BuyUpgradeMessage Read(ref PayloadReader reader) => new(reader.ReadString(), (UpgradeKind)reader.ReadByte());
}

/// <summary>S→C. Итог покупки улучшения: удалась ли, уровень после неё и текст для игрока. Перед ним приходит новый Profile.</summary>
public sealed record UpgradeResultMessage(UpgradeKind Kind, bool Success, byte Level, string Message) : IMessage
{
    public PacketType Type => PacketType.UpgradeResult;

    public void Write(PayloadWriter writer)
    {
        writer.WriteByte((byte)Kind);
        writer.WriteBool(Success);
        writer.WriteByte(Level);
        writer.WriteString(Message);
    }

    public static UpgradeResultMessage Read(ref PayloadReader reader) =>
        new((UpgradeKind)reader.ReadByte(), reader.ReadBool(), reader.ReadByte(), reader.ReadString());
}

public sealed record SkinSelectionResultMessage(byte SkinNumber, bool Success, string Message) : IMessage
{
    public PacketType Type => PacketType.SkinSelectionResult;

    public void Write(PayloadWriter writer)
    {
        writer.WriteByte(SkinNumber);
        writer.WriteBool(Success);
        writer.WriteString(Message);
    }

    public static SkinSelectionResultMessage Read(ref PayloadReader reader) =>
        new(reader.ReadByte(), reader.ReadBool(), reader.ReadString());
}

/// <summary>S→C. Профиль игрока: монеты, статистика, инвентарь и достижения.</summary>
public sealed record ProfileMessage(
    long UserId,
    string Login,
    int Coins,
    int BestScore,
    int RacesPlayed,
    int Wins,
    IReadOnlyList<InventoryItemInfo> Inventory,
    IReadOnlyList<AchievementInfo> Achievements,
    IReadOnlyList<Track> FinishedTracks) : IMessage
{
    public PacketType Type => PacketType.Profile;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteInt32(Coins);
        writer.WriteInt32(BestScore);
        writer.WriteInt32(RacesPlayed);
        writer.WriteInt32(Wins);
        writer.WriteList(Inventory, static (w, item) => item.Write(w));
        writer.WriteList(Achievements, static (w, item) => item.Write(w));
        writer.WriteList(FinishedTracks, static (w, track) => w.WriteByte((byte)track));
    }

    public static ProfileMessage Read(ref PayloadReader reader) =>
        new(
            reader.ReadInt64(),
            reader.ReadString(),
            reader.ReadInt32(),
            reader.ReadInt32(),
            reader.ReadInt32(),
            reader.ReadInt32(),
            reader.ReadList(InventoryItemInfo.Read),
            reader.ReadList(AchievementInfo.Read),
            reader.ReadList(static (ref PayloadReader r) => (Track)r.ReadByte()));
}

/// <summary>C→S. Таблица рекордов: лучший результат каждого игрока.</summary>
public sealed record GetTopScoresMessage(string Token, int Count) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.GetTopScores;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteInt32(Count);
    }

    public static GetTopScoresMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadInt32());
}

/// <summary>S→C. Таблица рекордов.</summary>
public sealed record TopScoresMessage(IReadOnlyList<ScoreEntry> Entries) : IMessage
{
    public PacketType Type => PacketType.TopScores;

    public void Write(PayloadWriter writer) => writer.WriteList(Entries, static (w, item) => item.Write(w));

    public static TopScoresMessage Read(ref PayloadReader reader) => new(reader.ReadList(ScoreEntry.Read));
}

/// <summary>C→S. Рекорды трасс: самый быстрый заезд на каждой трассе.</summary>
public sealed record GetTrackRecordsMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.GetTrackRecords;

    public void Write(PayloadWriter writer) => writer.WriteString(Token);

    public static GetTrackRecordsMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>S→C. Рекорды трасс. Трассы, на которых ещё никто не финишировал, в списке отсутствуют.</summary>
public sealed record TrackRecordsMessage(IReadOnlyList<TrackRecordEntry> Records) : IMessage
{
    public PacketType Type => PacketType.TrackRecords;

    public void Write(PayloadWriter writer) => writer.WriteList(Records, static (w, item) => item.Write(w));

    public static TrackRecordsMessage Read(ref PayloadReader reader) => new(reader.ReadList(TrackRecordEntry.Read));
}

/// <summary>C→S. Топ трассы: лучшие заезды по времени, по одному на игрока (не больше 100, обычно 10).</summary>
public sealed record GetTrackTopMessage(string Token, Track Track, int Count) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.GetTrackTop;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteByte((byte)Track);
        writer.WriteInt32(Count);
    }

    public static GetTrackTopMessage Read(ref PayloadReader reader) =>
        new(reader.ReadString(), (Track)reader.ReadByte(), reader.ReadInt32());
}

/// <summary>S→C. Топ трассы, от самого быстрого. Пустой список — на трассе ещё никто не финишировал.</summary>
public sealed record TrackTopMessage(Track Track, IReadOnlyList<TrackTopEntry> Entries) : IMessage
{
    public PacketType Type => PacketType.TrackTop;

    public void Write(PayloadWriter writer)
    {
        writer.WriteByte((byte)Track);
        writer.WriteList(Entries, static (w, item) => item.Write(w));
    }

    public static TrackTopMessage Read(ref PayloadReader reader) =>
        new((Track)reader.ReadByte(), reader.ReadList(TrackTopEntry.Read));
}

/// <summary>S→C. Получено новое достижение.</summary>
public sealed record AchievementUnlockedMessage(AchievementInfo Achievement) : IMessage
{
    public PacketType Type => PacketType.AchievementUnlocked;

    public void Write(PayloadWriter writer) => Achievement.Write(writer);

    public static AchievementUnlockedMessage Read(ref PayloadReader reader) => new(AchievementInfo.Read(ref reader));
}
