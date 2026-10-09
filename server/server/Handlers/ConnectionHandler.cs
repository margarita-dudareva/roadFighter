using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Handlers;

/// <summary>Служебные сообщения: handshake, heartbeat, общий чат.</summary>
internal sealed class ConnectionHandler(
    SessionManager sessions,
    IOptions<ServerOptions> options,
    ILogger<ConnectionHandler> logger)
{
    public void HandleHello(ClientSession session, HelloMessage hello)
    {
        if (hello.ProtocolVersion != ProtocolConstants.Version)
        {
            session.Disconnect(
                $"несовместимая версия протокола {hello.ProtocolVersion}",
                new ErrorMessage(
                    ErrorCode.UnsupportedVersion,
                    $"Версия протокола {hello.ProtocolVersion} не поддерживается, сервер: {ProtocolConstants.Version}."));
            return;
        }

        if (!session.CompleteHandshake())
        {
            session.Send(new ErrorMessage(ErrorCode.AlreadyAuthenticated, "Handshake уже выполнен."));
            return;
        }

        session.Send(new WelcomeMessage(session.Id, (int)options.Value.HeartbeatInterval.TotalMilliseconds));
    }

    public void HandlePing(ClientSession session, PingMessage ping) => session.Send(new PongMessage(ping.Timestamp));

    public void HandlePong(ClientSession session, PongMessage pong)
    {
        session.OnPong(pong);
        logger.LogDebug("Клиент {Session}: RTT {Rtt} мс", session, session.LastRttMs);
    }

    public void HandleChat(AuthenticatedUser user, ChatMessage chat)
    {
        logger.LogInformation("Чат {Login}: {Text}", user.Login, chat.Text);
        sessions.BroadcastToAuthenticated(new ChatBroadcastMessage(user.UserId, user.Login, chat.Text));
    }
}
