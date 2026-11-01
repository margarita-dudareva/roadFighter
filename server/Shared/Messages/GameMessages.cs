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

/// <summary>
/// S→C. Старт гонки. <paramref name="Seed"/> — зерно заезда, одно на всех игроков комнаты: из него клиенты
/// одинаково строят поток машин, грязь и декор, поэтому трасса у всех совпадает.
/// </summary>
public sealed record RaceStartedMessage(int RoomId, int TimeLimitSeconds, int Seed = 0) : IMessage
{
    public PacketType Type => PacketType.RaceStarted;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteInt32(TimeLimitSeconds);
        writer.WriteInt32(Seed);
    }

    public static RaceStartedMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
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

/// <summary>Что сейчас происходит с машиной — нужно соперникам, чтобы нарисовать её так же.</summary>
[Flags]
public enum RacerFlags : byte
{
    None = 0,
    /// <summary>Машину крутит после удара о другую машину.</summary>
    Spinning = 1,
    /// <summary>Машину заносит на грязи.</summary>
    Skidding = 2,
    /// <summary>Неуязвимость после удара (машина мигает).</summary>
    Blinking = 4,
    Finished = 8,
}

/// <summary>
/// C→S. Состояние своей машины во время заезда (клиент шлёт ~20 раз в секунду).
/// Координаты — в пикселях виртуального экрана: <paramref name="Distance"/> — сколько проехал от старта,
/// <paramref name="CarX"/> — центр машины внутри своей половины экрана (320 px).
/// Ответа нет; вне заезда сервер такие пакеты молча игнорирует.
/// </summary>
public sealed record PlayerStateMessage(string Token, float Distance, float CarX, float Speed, RacerFlags Flags) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.PlayerState;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteSingle(Distance);
        writer.WriteSingle(CarX);
        writer.WriteSingle(Speed);
        writer.WriteByte((byte)Flags);
    }

    public static PlayerStateMessage Read(ref PayloadReader reader) =>
        new(reader.ReadString(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), (RacerFlags)reader.ReadByte());
}

/// <summary>S→C. Состояние машины другого игрока комнаты (пересылка его <see cref="PlayerStateMessage"/>).</summary>
public sealed record OpponentStateMessage(long UserId, float Distance, float CarX, float Speed, RacerFlags Flags) : IMessage
{
    public PacketType Type => PacketType.OpponentState;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteSingle(Distance);
        writer.WriteSingle(CarX);
        writer.WriteSingle(Speed);
        writer.WriteByte((byte)Flags);
    }

    public static OpponentStateMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), (RacerFlags)reader.ReadByte());
}
