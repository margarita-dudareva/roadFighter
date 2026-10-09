using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoadFighter.Server.Security;

/// <summary>
/// Секретные ключи сервера. Берутся из конфигурации (Security:EncryptionKey / LoginHashKey,
/// например через переменные окружения), иначе — из файла ключей, который создаётся автоматически.
/// В репозиторий ключи не попадают.
/// </summary>
internal sealed class ServerKeys
{
    private const int KeySize = 32;

    public ServerKeys(IOptions<SecurityOptions> options, ILogger<ServerKeys> logger)
    {
        var settings = options.Value;
        if (settings.EncryptionKey is not null && settings.LoginHashKey is not null)
        {
            EncryptionKey = DecodeKey(settings.EncryptionKey, nameof(settings.EncryptionKey));
            LoginHashKey = DecodeKey(settings.LoginHashKey, nameof(settings.LoginHashKey));
            return;
        }

        var path = settings.KeyFile ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".roadfighter", "keys.json");

        if (File.Exists(path))
        {
            var stored = JsonSerializer.Deserialize<KeyFile>(File.ReadAllText(path))
                ?? throw new InvalidOperationException($"Файл ключей {path} пуст.");
            EncryptionKey = DecodeKey(stored.EncryptionKey, nameof(KeyFile.EncryptionKey));
            LoginHashKey = DecodeKey(stored.LoginHashKey, nameof(KeyFile.LoginHashKey));
            logger.LogInformation("Ключи шифрования загружены из {Path}.", path);
            return;
        }

        EncryptionKey = RandomNumberGenerator.GetBytes(KeySize);
        LoginHashKey = RandomNumberGenerator.GetBytes(KeySize);
        Save(path, new KeyFile(Convert.ToBase64String(EncryptionKey), Convert.ToBase64String(LoginHashKey)));
        logger.LogWarning(
            "Сгенерированы новые ключи шифрования: {Path}. Не удаляйте файл — без него существующие пользователи не смогут войти.",
            path);
    }

    public byte[] EncryptionKey { get; }

    public byte[] LoginHashKey { get; }

    private static byte[] DecodeKey(string base64, string name)
    {
        var key = Convert.FromBase64String(base64);
        return key.Length == KeySize
            ? key
            : throw new InvalidOperationException($"{SecurityOptions.SectionName}:{name} должен содержать {KeySize} байта в base64.");
    }

    private static void Save(string path, KeyFile keys)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(keys));
        if (!OperatingSystem.IsWindows())
        {
            // Читать ключи может только владелец (chmod 600).
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private sealed record KeyFile(string EncryptionKey, string LoginHashKey);
}
