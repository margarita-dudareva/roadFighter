using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server.Common;

/// <summary>Ожидаемая ошибка бизнес-логики, которая уходит клиенту как <see cref="ErrorMessage"/>.</summary>
internal sealed record OperationError(ErrorCode Code, string Message)
{
    public ErrorMessage ToMessage() => new(Code, Message);
}

/// <summary>Результат операции: значение или ошибка.</summary>
internal readonly record struct Result<T>(T? Value, OperationError? Error)
{
    public static Result<T> Ok(T value) => new(value, null);

    public static Result<T> Fail(ErrorCode code, string message) => new(default, new OperationError(code, message));

    public static implicit operator Result<T>(OperationError error) => new(default, error);
}
