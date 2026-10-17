namespace RoadFighter.Server.Sessions;

/// <summary>Кто из пользователей сейчас онлайн и через какое соединение.</summary>
internal sealed class PresenceService
{
    private readonly Lock _sync = new();
    private readonly Dictionary<long, ClientSession> _online = [];

    /// <summary>
    /// Отмечает пользователя онлайн. Возвращает предыдущее соединение этого пользователя
    /// (вход с другого устройства), если оно было.
    /// </summary>
    public ClientSession? SetOnline(long userId, ClientSession session)
    {
        lock (_sync)
        {
            _online.TryGetValue(userId, out var previous);
            _online[userId] = session;
            return previous == session ? null : previous;
        }
    }

    /// <summary>
    /// Снимает отметку онлайн, только если пользователь онлайн именно через <paramref name="session"/>.
    /// false — пользователь уже вошёл через другое соединение (или был офлайн).
    /// </summary>
    public bool SetOffline(long userId, ClientSession session)
    {
        lock (_sync)
        {
            return _online.TryGetValue(userId, out var current) && current == session && _online.Remove(userId);
        }
    }

    public ClientSession? Find(long userId)
    {
        lock (_sync)
        {
            return _online.GetValueOrDefault(userId);
        }
    }

    /// <summary>Снимок: все пользователи, которые сейчас онлайн.</summary>
    public IReadOnlyList<AuthenticatedUser> OnlineUsers()
    {
        lock (_sync)
        {
            return _online.Values.Select(s => s.User).OfType<AuthenticatedUser>().ToList();
        }
    }

    public bool IsOnline(long userId) => Find(userId) is not null;
}
