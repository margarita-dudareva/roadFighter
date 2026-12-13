using RoadFighter.Shared.Game;
using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C→S. Хост запускает гонку. Если он в комнате один — вторым участником будет бот.</summary>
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

/// <summary>Участник заезда: игрок или бот (у бота id отрицательный) и характеристики его машины.</summary>
public sealed record RaceParticipantInfo(
    long UserId, string Login, bool IsBot, float MaxSpeed, float Acceleration, float SteerSpeed, byte SkinNumber = CarSkins.Starter)
{
    public CarStats Stats => new(MaxSpeed, Acceleration, SteerSpeed);

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteBool(IsBot);
        writer.WriteSingle(MaxSpeed);
        writer.WriteSingle(Acceleration);
        writer.WriteSingle(SteerSpeed);
        writer.WriteByte(SkinNumber);
    }

    public static RaceParticipantInfo Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadString(), reader.ReadBool(),
            reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadByte());
}

/// <summary>
/// S→C. Старт гонки. <paramref name="Seed"/> — зерно заезда, одно на всех: из него и трассы сервер и клиенты одинаково
/// строят поток машин, грязь, препятствия и декор. <paramref name="TrackPieces"/> — длина трассы в кусках.
/// </summary>
public sealed record RaceStartedMessage(
    int RoomId,
    int TimeLimitSeconds,
    int Seed,
    Track Track,
    int TrackPieces,
    int TickRate,
    IReadOnlyList<RaceParticipantInfo> Participants) : IMessage
{
    public PacketType Type => PacketType.RaceStarted;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteInt32(TimeLimitSeconds);
        writer.WriteInt32(Seed);
        writer.WriteByte((byte)Track);
        writer.WriteInt32(TrackPieces);
        writer.WriteInt32(TickRate);
        writer.WriteList(Participants, static (w, item) => item.Write(w));
    }

    public static RaceStartedMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), (Track)reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadList(RaceParticipantInfo.Read));
}

/// <summary>
/// C→S. Ввод игрока — единственное, что клиент сообщает о своей машине. <paramref name="Inputs"/> — байты
/// <see cref="RaceInput.Pack"/> для тиков с номерами FirstSeq, FirstSeq+1, … Клиент каждый тик шлёт несколько
/// последних вводов, сервер берёт только новые. Ответа нет; вне заезда пакет молча игнорируется.
/// </summary>
public sealed record PlayerInputMessage(string Token, int FirstSeq, IReadOnlyList<byte> Inputs) : IAuthenticatedRequest
{
    /// <summary>Больше вводов в одном пакете не принимается.</summary>
    public const int MaxInputs = 16;

    public PacketType Type => PacketType.PlayerInput;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteInt32(FirstSeq);
        writer.WriteList(Inputs, static (w, item) => w.WriteByte(item));
    }

    public static PlayerInputMessage Read(ref PayloadReader reader) =>
        new(reader.ReadString(), reader.ReadInt32(), reader.ReadList(static (ref PayloadReader r) => r.ReadByte()));
}

/// <summary>Состояние одной машины в снапшоте и номер последнего ввода её игрока, который сервер уже применил.</summary>
public sealed record RacerSnapshotEntry(long UserId, int LastInputSeq, RacerState State)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteInt32(LastInputSeq);
        State.Write(writer);
    }

    public static RacerSnapshotEntry Read(ref PayloadReader reader) =>
        new(reader.ReadInt64(), reader.ReadInt32(), RacerState.Read(ref reader));
}

/// <summary>S→C. Снапшот заезда после тика <paramref name="Tick"/>: состояние всех машин (сервер — источник истины).</summary>
public sealed record RaceSnapshotMessage(int RoomId, int Tick, IReadOnlyList<RacerSnapshotEntry> Racers, WolfChaseState? Chase = null) : IMessage
{
    public PacketType Type => PacketType.RaceSnapshot;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteInt32(Tick);
        writer.WriteList(Racers, static (w, item) => item.Write(w));
        writer.WriteBool(Chase.HasValue);
        if (Chase is { } chase)
        {
            writer.WriteSingle(chase.X);
            writer.WriteSingle(chase.Distance);
            writer.WriteSingle(chase.FrontDistance);
            writer.WriteInt32(chase.Hits);
            writer.WriteBool(chase.Caught);
        }
    }

    public static RaceSnapshotMessage Read(ref PayloadReader reader)
    {
        var roomId = reader.ReadInt32();
        var tick = reader.ReadInt32();
        var racers = reader.ReadList(RacerSnapshotEntry.Read);
        WolfChaseState? chase = reader.ReadBool()
            ? new WolfChaseState(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadInt32(), reader.ReadBool())
            : null;
        return new RaceSnapshotMessage(roomId, tick, racers, chase);
    }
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
