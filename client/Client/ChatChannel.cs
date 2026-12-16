using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>
/// Общее у чата лобби и чата команды: отправка с проверкой длины и события для панели чата и игрового поля.
/// Строки хранят сами экраны: панель в лобби и поле заезда.
/// </summary>
public abstract class ChatChannel<TMessage>
{
    protected ChatChannel(ServerConnection server)
    {
        Server = server;
        Server.MessageReceived += OnMessage;
    }

    protected ServerConnection Server { get; }

    /// <summary>Логин вошедшего игрока — чтобы отличать свои сообщения.</summary>
    public string? MyLogin => Server.Session?.Login;

    /// <summary>Новое сообщение в этом чате.</summary>
    public event Action<TMessage>? MessageAdded;

    /// <summary>Служебная строка: сообщение не отправлено и почему.</summary>
    public event Action<string>? NoticeShown;

    /// <summary>Переписку нужно стереть (вышли из комнаты или из аккаунта).</summary>
    public event Action? Cleared;

    public void Send(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return;
        if (text.Length > ProtocolConstants.MaxChatLength)
        {
            ShowNotice($"Слишком длинное сообщение — не больше {ProtocolConstants.MaxChatLength} символов.");
            return;
        }

        Server.Post(CreateMessage(text), ShowNotice);
    }

    /// <summary>Вышли из аккаунта или потеряли соединение.</summary>
    public virtual void Reset() => Cleared?.Invoke();

    protected abstract IMessage CreateMessage(string text);

    protected abstract void OnMessage(IMessage message);

    protected void Add(TMessage message) => MessageAdded?.Invoke(message);

    protected void ShowNotice(string text) => NoticeShown?.Invoke(text);
}
