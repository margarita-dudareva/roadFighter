using Microsoft.Extensions.Logging;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Handlers;

/// <summary>Базовая обработка: handshake, heartbeat, echo и чат.</summary>
internal sealed class MessageHandler(SessionManager sessions, ServerOptions options, ILogger<MessageHandler> logger)
    : IMessageHandler
{
    public void Handle(ClientSession session, IMessage message)
    {
        // До handshake разрешены только служебные сообщения.
        if (!session.IsAuthenticated && message is not (HelloMessage or PingMessage or PongMessage or DisconnectMessage))
        {
            session.Send(new ErrorMessage(ErrorCode.NotAuthenticated, "Сначала отправьте Hello."));
            return;
        }

        switch (message)
        {
            case HelloMessage hello:
                HandleHello(session, hello);
                break;

            case PingMessage ping:
                session.Send(new PongMessage(ping.Timestamp));
                break;

            case PongMessage pong:
                session.OnPong(pong);
                logger.LogDebug("Клиент {Session}: RTT {Rtt} мс", session, session.LastRttMs);
                break;

            case EchoMessage echo:
                session.Send(echo);
                break;

            case ChatMessage chat:
                logger.LogInformation("Чат {Session}: {Text}", session, chat.Text);
                sessions.BroadcastToAuthenticated(new ChatBroadcastMessage(session.Id, session.PlayerName!, chat.Text));
                break;

            case DisconnectMessage disconnect:
                session.Disconnect($"клиент вышел: {disconnect.Reason}");
                break;

            default:
                session.Send(new ErrorMessage(
                    ErrorCode.UnexpectedPacket,
                    $"Пакет {message.Type} не должен приходить от клиента."));
                break;
        }
    }

    private void HandleHello(ClientSession session, HelloMessage hello)
    {
        if (session.IsAuthenticated)
        {
            session.Send(new ErrorMessage(ErrorCode.AlreadyAuthenticated, "Handshake уже выполнен."));
            return;
        }

        if (hello.ProtocolVersion != ProtocolConstants.Version)
        {
            session.Disconnect(
                $"несовместимая версия протокола {hello.ProtocolVersion}",
                new ErrorMessage(
                    ErrorCode.UnsupportedVersion,
                    $"Версия протокола {hello.ProtocolVersion} не поддерживается, сервер: {ProtocolConstants.Version}."));
            return;
        }

        var name = hello.PlayerName.Trim();
        if (!IsValidPlayerName(name))
        {
            session.Send(new ErrorMessage(
                ErrorCode.InvalidPlayerName,
                $"Имя должно содержать 1..{ProtocolConstants.MaxPlayerNameLength} символов без управляющих."));
            return;
        }

        session.Authenticate(name);
        session.Send(new WelcomeMessage(session.Id, (int)options.HeartbeatInterval.TotalMilliseconds));
        logger.LogInformation("Клиент {Session} прошёл handshake.", session);
    }

    private static bool IsValidPlayerName(string name) =>
        name.Length is > 0 and <= ProtocolConstants.MaxPlayerNameLength
        && !name.Any(char.IsControl);
}
