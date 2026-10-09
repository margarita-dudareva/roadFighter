using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C→S. Хост запускает гонку (нужно минимум 2 игрока).</summary>
public sealed record StartGameMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.StartGame;

    public void Write(PayloadWriter writer) => writer.WriteString(Token);

    public static StartGameMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>S→C. Начался обратный отсчёт перед стартом.</summary>
public sealed record GameCountdownMessage(int RoomId, int Seconds) : IMessage
{
    public PacketType Type => PacketType.GameCountdown;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteInt32(Seconds);
    }

    public static GameCountdownMessage Read(ref PayloadReader reader) => new(reader.ReadInt32(), reader.ReadInt32());
}

/// <summary>S→C. Старт гонки.</summary>
public sealed record RaceStartedMessage(int RoomId, int TimeLimitSeconds) : IMessage
{
    public PacketType Type => PacketType.RaceStarted;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteInt32(TimeLimitSeconds);
    }

    public static RaceStartedMessage Read(ref PayloadReader reader) => new(reader.ReadInt32(), reader.ReadInt32());
}

/// <summary>C→S. Игрок доехал до финиша с указанным счётом.</summary>
public sealed record FinishRaceMessage(string Token, int Score) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.FinishRace;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteInt32(Score);
    }

    public static FinishRaceMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadInt32());
}

/// <summary>S→C. Итоги гонки (результаты уже сохранены в БД, монеты начислены).</summary>
public sealed record RaceResultsMessage(int RoomId, IReadOnlyList<RaceResultEntry> Results) : IMessage
{
    public PacketType Type => PacketType.RaceResults;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteList(Results, static (w, item) => item.Write(w));
    }

    public static RaceResultsMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadList(RaceResultEntry.Read));
}
