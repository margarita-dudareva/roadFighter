using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C→S. Список открытых (не приватных) комнат.</summary>
public sealed record ListRoomsMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.ListRooms;

    public void Write(PayloadWriter writer) => writer.WriteString(Token);

    public static ListRoomsMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>S→C. Список комнат.</summary>
public sealed record RoomListMessage(IReadOnlyList<RoomInfo> Rooms) : IMessage
{
    public PacketType Type => PacketType.RoomList;

    public void Write(PayloadWriter writer) => writer.WriteList(Rooms, static (w, item) => item.Write(w));

    public static RoomListMessage Read(ref PayloadReader reader) => new(reader.ReadList(RoomInfo.Read));
}

/// <summary>C→S. Создать комнату и войти в неё хостом. В приватную комнату можно войти только по приглашению.</summary>
public sealed record CreateRoomMessage(string Token, string Name, byte MaxPlayers, bool IsPrivate, Track Track = Track.Suburbs) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.CreateRoom;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteString(Name);
        writer.WriteByte(MaxPlayers);
        writer.WriteBool(IsPrivate);
        writer.WriteByte((byte)Track);
    }

    public static CreateRoomMessage Read(ref PayloadReader reader) =>
        new(reader.ReadString(), reader.ReadString(), reader.ReadByte(), reader.ReadBool(), (Track)reader.ReadByte());
}

/// <summary>C→S. Войти в комнату по id (в том числе по приглашению).</summary>
public sealed record JoinRoomMessage(string Token, int RoomId) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.JoinRoom;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteInt32(RoomId);
    }

    public static JoinRoomMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadInt32());
}

/// <summary>C→S. Выйти из текущей комнаты.</summary>
public sealed record LeaveRoomMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.LeaveRoom;

    public void Write(PayloadWriter writer) => writer.WriteString(Token);

    public static LeaveRoomMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>S→C. Состояние комнаты — рассылается всем её игрокам при любом изменении.</summary>
public sealed record RoomStateMessage(RoomInfo Room, IReadOnlyList<RoomPlayerInfo> Players) : IMessage
{
    public PacketType Type => PacketType.RoomState;

    public void Write(PayloadWriter writer)
    {
        Room.Write(writer);
        writer.WriteList(Players, static (w, item) => item.Write(w));
    }

    public static RoomStateMessage Read(ref PayloadReader reader) =>
        new(RoomInfo.Read(ref reader), reader.ReadList(RoomPlayerInfo.Read));
}

/// <summary>S→C. Игрок покинул комнату (сам или комната закрыта).</summary>
public sealed record RoomLeftMessage(int RoomId, string Reason) : IMessage
{
    public PacketType Type => PacketType.RoomLeft;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteString(Reason);
    }

    public static RoomLeftMessage Read(ref PayloadReader reader) => new(reader.ReadInt32(), reader.ReadString());
}

/// <summary>
/// C→S. Быстрый поиск: сервер сведёт со случайным соперником из очереди.
/// Гонка пройдёт на трассе того, кто стоял в очереди первым.
/// </summary>
public sealed record QuickMatchMessage(string Token, Track Track = Track.Suburbs) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.QuickMatch;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteByte((byte)Track);
    }

    public static QuickMatchMessage Read(ref PayloadReader reader) => new(reader.ReadString(), (Track)reader.ReadByte());
}

/// <summary>C→S. Отменить быстрый поиск.</summary>
public sealed record CancelQuickMatchMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.CancelQuickMatch;

    public void Write(PayloadWriter writer) => writer.WriteString(Token);

    public static CancelQuickMatchMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>C→S. Хозяин выбирает трассу для следующего заезда. Ответ — обновлённый RoomState.</summary>
public sealed record SetRoomTrackMessage(string Token, Track Track) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.SetRoomTrack;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteByte((byte)Track);
    }

    public static SetRoomTrackMessage Read(ref PayloadReader reader) =>
        new(reader.ReadString(), (Track)reader.ReadByte());
}

/// <summary>C→S. Пригласить друга (он должен быть онлайн) в свою текущую комнату.</summary>
public sealed record InviteToRoomMessage(string Token, string FriendLogin) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.InviteToRoom;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteString(FriendLogin);
    }

    public static InviteToRoomMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadString());
}

/// <summary>
/// C→S. Хозяин комнаты удаляет игрока из команды (только пока гонка не началась). Удалённый получает
/// <see cref="RoomLeftMessage"/>, остальные — <see cref="RoomStateMessage"/>, хозяин — <see cref="AckMessage"/>.
/// В приватную комнату удалённый может вернуться только по новому приглашению.
/// </summary>
public sealed record KickFromRoomMessage(string Token, long UserId) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.KickFromRoom;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteInt64(UserId);
    }

    public static KickFromRoomMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadInt64());
}

/// <summary>
/// C→S. Сообщение в чат своей комнаты (команды). Текст — от 1 до <see cref="ProtocolConstants.MaxChatLength"/> символов
/// после обрезки пробелов. Его получают все игроки комнаты, включая отправителя, как <see cref="RoomChatBroadcastMessage"/>.
/// </summary>
public sealed record RoomChatMessage(string Token, string Text) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.RoomChat;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteString(Text);
    }

    public static RoomChatMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadString());
}

/// <summary>S→C. Сообщение чата комнаты — рассылается всем её игрокам.</summary>
public sealed record RoomChatBroadcastMessage(int RoomId, long SenderId, string SenderLogin, string Text) : IMessage
{
    public PacketType Type => PacketType.RoomChatBroadcast;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteInt64(SenderId);
        writer.WriteString(SenderLogin);
        writer.WriteString(Text);
    }

    public static RoomChatBroadcastMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt64(), reader.ReadString(), reader.ReadString());
}

/// <summary>S→C. Приглашение в комнату от друга. Принять — отправить <see cref="JoinRoomMessage"/>.</summary>
public sealed record RoomInviteMessage(int RoomId, string RoomName, long FromUserId, string FromLogin) : IMessage
{
    public PacketType Type => PacketType.RoomInvite;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt32(RoomId);
        writer.WriteString(RoomName);
        writer.WriteInt64(FromUserId);
        writer.WriteString(FromLogin);
    }

    public static RoomInviteMessage Read(ref PayloadReader reader) =>
        new(reader.ReadInt32(), reader.ReadString(), reader.ReadInt64(), reader.ReadString());
}
