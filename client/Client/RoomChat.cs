using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>
/// Чат комнаты (команды). Его сообщения показывают и панель в лобби, и игровое поле во время заезда.
/// Вышли из комнаты или пришло сообщение уже из другой комнаты — переписка стирается.
/// Отказы сервера (длина, спам) приходят сюда: общий чат лобби их не дублирует.
/// </summary>
public sealed class RoomChat(ServerConnection server) : ChatChannel<RoomChatBroadcastMessage>(server)
{
    private int _roomId;

    public override void Reset()
    {
        _roomId = 0;
        base.Reset();
    }

    protected override IMessage CreateMessage(string text) => new RoomChatMessage(Server.Token, text);

    protected override void OnMessage(IMessage message)
    {
        switch (message)
        {
            case RoomChatBroadcastMessage chat:
                if (chat.RoomId != _roomId)
                {
                    // сообщение уже из новой комнаты — старую переписку не показываем
                    _roomId = chat.RoomId;
                    base.Reset();
                }
                Add(chat);
                break;

            case RoomLeftMessage:
                Reset();
                break;

            case ErrorMessage { Code: ErrorCode.InvalidChatMessage or ErrorCode.ChatSpam } error:
                ShowNotice(error.Message);
                break;
        }
    }
}
