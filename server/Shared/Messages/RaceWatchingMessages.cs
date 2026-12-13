using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

public sealed record GetLiveRacesMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.GetLiveRaces;
    public void Write(PayloadWriter writer) => writer.WriteString(Token);
    public static GetLiveRacesMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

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

public sealed record LiveRacesMessage(IReadOnlyList<LiveRaceInfo> Races) : IMessage
{
    public PacketType Type => PacketType.LiveRaces;
    public void Write(PayloadWriter writer) => writer.WriteList(Races, static (w, race) => race.Write(w));
    public static LiveRacesMessage Read(ref PayloadReader reader) => new(reader.ReadList(LiveRaceInfo.Read));
}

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
