using System.Text;
using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>C→S. Регистрация. При успехе сервер сразу выполняет вход и отвечает <see cref="AuthSuccessMessage"/>.</summary>
public sealed record RegisterMessage(string Login, string Password) : IMessage
{
    public PacketType Type => PacketType.Register;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Login);
        writer.WriteString(Password);
    }

    public static RegisterMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadString());

    // Пароль не должен попадать в логи.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Login = {Login}, Password = ***");
        return true;
    }
}

/// <summary>C→S. Вход по логину и паролю.</summary>
public sealed record LoginMessage(string Login, string Password) : IMessage
{
    public PacketType Type => PacketType.Login;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Login);
        writer.WriteString(Password);
    }

    public static LoginMessage Read(ref PayloadReader reader) => new(reader.ReadString(), reader.ReadString());

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Login = {Login}, Password = ***");
        return true;
    }
}

/// <summary>S→C. Успешный вход: токен нужно передавать в каждом запросе, требующем авторизации.</summary>
public sealed record AuthSuccessMessage(string Token, long UserId, string Login, long ExpiresAtUnixMs) : IMessage
{
    public PacketType Type => PacketType.AuthSuccess;

    public void Write(PayloadWriter writer)
    {
        writer.WriteString(Token);
        writer.WriteInt64(UserId);
        writer.WriteString(Login);
        writer.WriteInt64(ExpiresAtUnixMs);
    }

    public static AuthSuccessMessage Read(ref PayloadReader reader) =>
        new(reader.ReadString(), reader.ReadInt64(), reader.ReadString(), reader.ReadInt64());
}

/// <summary>C→S. Выход: токен аннулируется, соединение остаётся открытым.</summary>
public sealed record LogoutMessage(string Token) : IAuthenticatedRequest
{
    public PacketType Type => PacketType.Logout;

    public void Write(PayloadWriter writer) => writer.WriteString(Token);

    public static LogoutMessage Read(ref PayloadReader reader) => new(reader.ReadString());
}
