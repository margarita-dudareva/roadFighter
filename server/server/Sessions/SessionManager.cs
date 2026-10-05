using System.Collections.Concurrent;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Sessions;

/// <summary>Реестр подключённых клиентов. Потокобезопасен.</summary>
internal sealed class SessionManager
{
    private readonly ConcurrentDictionary<int, ClientSession> _sessions = new();
    private int _lastSessionId;

    public int Count => _sessions.Count;

    public ICollection<ClientSession> All => _sessions.Values;

    public int NextSessionId() => Interlocked.Increment(ref _lastSessionId);

    public void Add(ClientSession session)
    {
        if (!_sessions.TryAdd(session.Id, session))
        {
            throw new InvalidOperationException($"Сессия #{session.Id} уже зарегистрирована.");
        }
    }

    public void Remove(ClientSession session) => _sessions.TryRemove(session.Id, out _);

    /// <summary>Рассылает сообщение всем клиентам, прошедшим handshake.</summary>
    public void BroadcastToAuthenticated(IMessage message)
    {
        // Сериализуем один раз, а не для каждого получателя.
        var packet = MessageSerializer.Serialize(message);
        foreach (var session in _sessions.Values)
        {
            if (session.IsAuthenticated)
            {
                session.Send(packet);
            }
        }
    }
}
