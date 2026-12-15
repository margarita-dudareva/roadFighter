using RoadFighter.Server.Common;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Sessions;

/// <summary>Чат, в который пишет игрок: общий (лобби) или своей комнаты.</summary>
internal enum ChatChannel
{
    Lobby,
    Room,
}

/// <summary>
/// Фильтр чата одного соединения: длина сообщения, не больше <see cref="BurstLimit"/> сообщений за
/// <see cref="BurstWindow"/> (на оба чата вместе) и без повтора одного и того же текста в том же чате подряд.
/// </summary>
internal sealed class ChatGuard(Func<long>? clockMs = null)
{
    public const int BurstLimit = 5;
    public static readonly TimeSpan BurstWindow = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan RepeatWindow = TimeSpan.FromSeconds(30);

    private readonly Func<long> _clockMs = clockMs ?? (() => Environment.TickCount64);
    private readonly Lock _lock = new();
    private readonly Queue<long> _sentAt = new();
    private readonly Dictionary<ChatChannel, (string Text, long At)> _last = [];

    /// <summary>Переводы строк и прочие управляющие символы — в пробелы (сообщение показывается одной строкой), края обрезаются.</summary>
    public static string Clean(string text) =>
        new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();

    /// <summary>Проверяет очищенный текст; если сообщение можно отправить — запоминает его для лимита. Иначе — ошибка для клиента.</summary>
    public OperationError? Check(ChatChannel channel, string text)
    {
        if (text.Length is 0 or > ProtocolConstants.MaxChatLength)
            return new OperationError(ErrorCode.InvalidChatMessage, $"Сообщение — от 1 до {ProtocolConstants.MaxChatLength} символов.");

        lock (_lock)
        {
            var now = _clockMs();
            while (_sentAt.Count > 0 && now - _sentAt.Peek() >= BurstWindow.TotalMilliseconds)
                _sentAt.Dequeue();

            if (_last.TryGetValue(channel, out var last)
                && now - last.At < RepeatWindow.TotalMilliseconds
                && string.Equals(last.Text, text, StringComparison.OrdinalIgnoreCase))
                return new OperationError(ErrorCode.ChatSpam, "Это сообщение уже отправлено — не повторяйте его.");

            if (_sentAt.Count >= BurstLimit)
            {
                var waitSeconds = (int)Math.Ceiling((BurstWindow.TotalMilliseconds - (now - _sentAt.Peek())) / 1000);
                return new OperationError(ErrorCode.ChatSpam, $"Слишком часто. Подождите {Math.Max(waitSeconds, 1)} с.");
            }

            _sentAt.Enqueue(now);
            _last[channel] = (text, now);
            return null;
        }
    }
}
