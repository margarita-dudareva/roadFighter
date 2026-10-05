namespace RoadFighter.Shared.Protocol;

/// <summary>
/// Нарушение протокола удалённой стороной (битый кадр, неизвестный тип, усечённый payload).
/// Соединение после такой ошибки дальше использовать нельзя.
/// </summary>
public sealed class ProtocolException : Exception
{
    public ProtocolException()
    {
    }

    public ProtocolException(string message)
        : base(message)
    {
    }

    public ProtocolException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
