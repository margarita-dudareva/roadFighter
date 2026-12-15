using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>Общий чат лобби: сообщения всех вошедших игроков. История живёт, пока игрок в аккаунте.</summary>
public sealed class LobbyChat
{
    private readonly ServerConnection _server;
    private readonly List<ChatBroadcastMessage> _messages = new();

    public LobbyChat(ServerConnection server)
    {
        _server = server;
        _server.MessageReceived += OnMessage;
    }

    public IReadOnlyList<ChatBroadcastMessage> Messages => _messages;

    public event Action<ChatBroadcastMessage>? MessageAdded;

    /// <summary>Служебная строка: сообщение не отправлено и почему (ответы сервера показывает <see cref="RoomChat"/>).</summary>
    public event Action<string>? NoticeShown;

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
            await _server.SendAsync(new ChatMessage(_server.Token, text));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            NoticeShown?.Invoke("Нет соединения с сервером.");
        }
    }

    /// <summary>Вышли из аккаунта или потеряли соединение.</summary>
    public void Reset()
    {
        _messages.Clear();
        Cleared?.Invoke();
    }

    private void OnMessage(IMessage message)
    {
        if (message is not ChatBroadcastMessage chat)
            return;

        _messages.Add(chat);
        if (_messages.Count > RoomChat.HistorySize)
            _messages.RemoveAt(0);
        MessageAdded?.Invoke(chat);
    }
}
