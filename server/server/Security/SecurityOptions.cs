namespace RoadFighter.Server.Security;

/// <summary>Настройки безопасности (секция <c>Security</c>).</summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>Ключ AES-256 для шифрования логинов (base64, 32 байта).</summary>
    public string? EncryptionKey { get; set; }

    /// <summary>Ключ HMAC-SHA256 для хэша логина, по которому идёт поиск (base64, 32 байта).</summary>
    public string? LoginHashKey { get; set; }

    /// <summary>
    /// Файл с ключами, если они не заданы явно. При первом запуске ключи генерируются и
    /// сохраняются сюда. Потеря файла = невозможность войти существующим пользователям.
    /// По умолчанию <c>~/.roadfighter/keys.json</c>.
    /// </summary>
    public string? KeyFile { get; set; }

    /// <summary>Число итераций PBKDF2-SHA256 для новых паролей.</summary>
    public int PasswordIterations { get; set; } = 100_000;

    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromHours(12);

    /// <summary>После стольких неудачных входов подряд соединение закрывается.</summary>
    public int MaxFailedLoginAttempts { get; set; } = 5;
}
