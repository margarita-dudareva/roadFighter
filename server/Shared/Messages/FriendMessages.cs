using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C→S. Добавить друга по логину. Дружба взаимная: оба получают <see cref="FriendUpdateMessage"/>.</summary>
public sealed record AddFriendMessage(string Token, string Login) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.AddFriend;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteString(Login);
    }

    public static AddFriendMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadString());
}

/// <summary>C→S. Удалить друга по логину.</summary>
public sealed record RemoveFriendMessage(string Token, string Login) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.RemoveFriend;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteString(Login);
    }

    public static RemoveFriendMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadString());
}

/// <summary>C→S. Список друзей с онлайн-статусом.</summary>
public sealed record GetFriendsMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.GetFriends;

    public void Write(PayloadWriter writer) => writer.WriteString(Token);

    public static GetFriendsMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}

/// <summary>S→C. Список друзей.</summary>
public sealed record FriendListMessage(IReadOnlyList<FriendInfo> Friends) : IMessage
{
    public PacketType Type => PacketType.FriendList;

    public void Write(PayloadWriter writer) => writer.WriteList(Friends, static (w, item) => item.Write(w));

    public static FriendListMessage Read(ref PayloadReader reader) => new(reader.ReadList(FriendInfo.Read));
}

/// <summary>S→C. Друг добавлен или изменился его онлайн-статус.</summary>
public sealed record FriendUpdateMessage(FriendInfo Friend) : IMessage
{
    public PacketType Type => PacketType.FriendUpdate;

    public void Write(PayloadWriter writer) => Friend.Write(writer);

    public static FriendUpdateMessage Read(ref PayloadReader reader) => new(FriendInfo.Read(ref reader));
}

/// <summary>S→C. Дружба удалена (вами или другом).</summary>
public sealed record FriendRemovedMessage(long UserId, string Login) : IMessage
{
    public PacketType Type => PacketType.FriendRemoved;

    public void Write(PayloadWriter writer)
    {
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
    }

    public static FriendRemovedMessage Read(ref PayloadReader reader) => new(reader.ReadInt64(), reader.ReadString());
}
