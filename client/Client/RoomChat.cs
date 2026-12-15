using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>
/// Чат комнаты (команды): история сообщений текущей комнаты и отправка. Одну историю показывают
/// и панель в лобби, и игровое поле во время заезда. Вышли из комнаты — история очищается.
/// </summary>
public sealed class RoomChat
{
    /// <summary>Сколько последних сообщений хранить.</summary>
    public const int HistorySize = 50;

    private readonly ServerConnection _server;
    private readonly List<RoomChatBroadcastMessage> _messages = new();
    private int _roomId;

    public RoomChat(ServerConnection server)
    {
        _server = server;
        _server.MessageReceived += OnMessage;
    }

    public IReadOnlyList<RoomChatBroadcastMessage> Messages => _messages;

    /// <summary>Логин вошедшего игрока — чтобы отличать свои сообщения.</summary>
    public string? MyLogin => _server.Session?.Login;

    /// <summary>Новое сообщение в чате комнаты.</summary>
    public event Action<RoomChatBroadcastMessage>? MessageAdded;

    /// <summary>Служебная строка: сообщение не отправлено и почему.</summary>
    public event Action<string>? NoticeShown;

    /// <summary>История очищена (вышли из комнаты или из аккаунта).</summary>
    public event Action? Cleared;

    public async void Send(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return;
        if (text.Length > ProtocolConstants.MaxChatLength)
        {
            NoticeShown?.Invoke($"Слишком длинное сообщение — не больше {ProtocolConstants.MaxChatLength} символов.");
            return;
        }

        try
        {
            await _server.SendAsync(new RoomChatMessage(_server.Token, text));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            NoticeShown?.Invoke("Нет соединения с сервером.");
        }
    }

    /// <summary>Вышли из аккаунта или потеряли соединение.</summary>
    public void Reset()
    {
        _roomId = 0;
        Clear();
    }

    private void OnMessage(IMessage message)
    {
        switch (message)
        {
            case RoomChatBroadcastMessage chat:
                if (chat.RoomId != _roomId)
                {
                    // сообщение уже из новой комнаты — старую переписку не показываем
                    _roomId = chat.RoomId;
                    Clear();
                }
                _messages.Add(chat);
                if (_messages.Count > HistorySize)
                    _messages.RemoveAt(0);
                MessageAdded?.Invoke(chat);
                break;

            case RoomLeftMessage:
                Reset();
                break;

            case ErrorMessage { Code: ErrorCode.InvalidChatMessage or ErrorCode.ChatSpam } error:
                NoticeShown?.Invoke(error.Message);
                break;
        }
    }

    private void Clear()
    {
        _messages.Clear();
        Cleared?.Invoke();
    }
}
