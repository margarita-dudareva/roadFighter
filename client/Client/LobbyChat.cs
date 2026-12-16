using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>Общий чат лобби: сообщения всех вошедших игроков (отказы сервера показывает <see cref="RoomChat"/>).</summary>
public sealed class LobbyChat(ServerConnection server) : ChatChannel<ChatBroadcastMessage>(server)
{
    protected override IMessage CreateMessage(string text) => new ChatMessage(Server.Token, text);

    protected override void OnMessage(IMessage message)
    {
        if (message is ChatBroadcastMessage chat)
            Add(chat);
    }
}
