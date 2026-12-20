using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

// Сообщения зрительского режима (Spectator Mode). Сценарий:
//   1. клиент просит список идущих заездов (GetLiveRaces) — сервер отвечает LiveRaces;
//   2. клиент выбирает заезд (WatchRace) — сервер отвечает RaceWatchStatus (принят / отказ: приватная команда,
//      заезд уже кончился) и, если принят, присылает RaceStarted, а дальше те же RaceSnapshot и RaceResults,
//      что и игрокам этой комнаты;
//   3. StopWatchingRace — перестать смотреть. Зритель ничего не отправляет в заезд: ввода от него сервер не ждёт.
// Каждый класс пишет поля в payload в том же порядке, в каком читает (см. docs/messages.md).

/// <summary>Клиент → сервер: «какие заезды сейчас можно посмотреть?»</summary>
public sealed record GetLiveRacesMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.GetLiveRaces;
    public void Write(PayloadWriter writer) => writer.WriteString(Token);
    public static GetLiveRacesMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>Одна строка списка заездов: номер комнаты, трасса и логины участников.</summary>
public sealed record LiveRaceInfo(int RoomId, Track Track, IReadOnlyList<string> Logins)
{
    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteByte((byte)Track);
        writer.WriteList(Logins, static (w, login) => w.WriteString(login));
    }

    public static LiveRaceInfo Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), (Track)reader.ReadByte(), reader.ReadList(static (ref PayloadReader r) => r.ReadString()));
}

/// <summary>Сервер → клиент: заезды, которые идут прямо сейчас и открыты для зрителей.</summary>
public sealed record LiveRacesMessage(IReadOnlyList<LiveRaceInfo> Races) : IMessage
{
    public PacketType Type => PacketType.LiveRaces;
    public void Write(PayloadWriter writer) => writer.WriteList(Races, static (w, race) => race.Write(w));
    public static LiveRacesMessage Read(ref PayloadReader reader) => new(reader.ReadList(LiveRaceInfo.Read));
}

/// <summary>Клиент → сервер: «хочу смотреть заезд в комнате RoomId».</summary>
public sealed record WatchRaceMessage(string Token, int RoomId) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.WatchRace;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteInt32(RoomId);
    }

    public static WatchRaceMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadInt32());
}

/// <summary>Клиент → сервер: перестать получать снапшоты этого заезда (зритель вернулся в лобби).</summary>
public sealed record StopWatchingRaceMessage(string Token, int RoomId) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.StopWatchingRace;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteInt32(RoomId);
    }

    public static StopWatchingRaceMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadInt32());
}

/// <summary>Подтверждение просмотра, отказ или досрочное завершение наблюдаемого заезда.</summary>
public sealed record RaceWatchStatusMessage(int RoomId, bool Accepted, string Message) : IMessage
{
    public PacketType Type => PacketType.RaceWatchStatus;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteBool(Accepted);
        writer.WriteString(Message);
    }

    public static RaceWatchStatusMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadBool(), reader.ReadString());
}
