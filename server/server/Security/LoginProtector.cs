using System.Security.Cryptography;
using System.Text;

namespace RoadFighter.Server.Security;

/// <summary>
/// Защита логина в БД:
/// <list type="bullet">
///   <item>для поиска — HMAC-SHA256 от нормализованного логина (детерминирован, но без ключа не подобрать);</item>
///   <item>для отображения — AES-256-GCM со случайным nonce: <c>[nonce 12][tag 16][ciphertext]</c>.</item>
/// </list>
/// </summary>
internal sealed class LoginProtector(ServerKeys keys)
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    /// <summary>Логины сравниваются без учёта регистра и пробелов по краям.</summary>
    public static string Normalize(string login) => login.Trim().ToLowerInvariant();

    public byte[] ComputeLookupHash(string login) =>
        HMACSHA256.HashData(keys.LoginHashKey, Encoding.UTF8.GetBytes(Normalize(login)));

    public byte[] Encrypt(string login)
    {
        var plaintext = Encoding.UTF8.GetBytes(login);
        var result = new byte[NonceSize + TagSize + plaintext.Length];
        var nonce = result.AsSpan(0, NonceSize);
        var tag = result.AsSpan(NonceSize, TagSize);
        var ciphertext = result.AsSpan(NonceSize + TagSize);

        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(keys.EncryptionKey, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        return result;
    }

    public string Decrypt(byte[] data)
    {
        if (data.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Зашифрованный логин повреждён.");
        }

        var nonce = data.AsSpan(0, NonceSize);
        var tag = data.AsSpan(NonceSize, TagSize);
        var ciphertext = data.AsSpan(NonceSize + TagSize);
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(keys.EncryptionKey, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return Encoding.UTF8.GetString(plaintext);
    }
}
