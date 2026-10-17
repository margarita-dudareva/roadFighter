namespace RoadFighter.Client;

/// <summary>
/// Бета-режим для разработки: клиент сам входит тестовым аккаунтом и сразу открывает лобби.
/// Включается аргументом <c>--beta</c> (аккаунт «Beta») или <c>--beta=Имя</c> (чтобы запустить
/// несколько клиентов под разными именами), либо переменной <c>RF_BETA</c> (<c>1</c> или имя).
/// </summary>
internal static class BetaMode
{
    private const string DefaultUser = "Beta";

    /// <summary>Пароль тестовых аккаунтов. Только для разработки.</summary>
    public const string Password = "beta-password";

    /// <returns>Имя тестового аккаунта или <c>null</c>, если бета-режим выключен.</returns>
    public static string? TryGetUser()
    {
        foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
        {
            if (arg == "--beta")
                return DefaultUser;
            if (arg.StartsWith("--beta=", StringComparison.Ordinal) && arg.Length > "--beta=".Length)
                return arg["--beta=".Length..];
        }

        var env = Environment.GetEnvironmentVariable("RF_BETA");
        return string.IsNullOrWhiteSpace(env) || env == "0" ? null : env == "1" ? DefaultUser : env;
    }
}
