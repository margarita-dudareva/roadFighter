using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace RoadFighter.Server.Security;

internal sealed record PasswordHash(byte[] Hash, byte[] Salt, int Iterations);

/// <summary>Хэширование паролей: PBKDF2-SHA256 с уникальной 16-байтной солью.</summary>
internal sealed class PasswordHasher(IOptions<SecurityOptions> options)
{
    private const int SaltSize = 16;
    private const int HashSize = 32;

    private static readonly HashAlgorithmName Algorithm = HashAlgorithmName.SHA256;

    public PasswordHash Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var iterations = options.Value.PasswordIterations;
        return new PasswordHash(Derive(password, salt, iterations), salt, iterations);
    }

    /// <summary>Проверка пароля. Число итераций берётся из БД — его можно повышать без миграции.</summary>
    public bool Verify(string password, byte[] expectedHash, byte[] salt, int iterations) =>
        CryptographicOperations.FixedTimeEquals(Derive(password, salt, iterations), expectedHash);

    /// <summary>
    /// Холостое вычисление для несуществующего логина: время ответа не выдаёт,
    /// зарегистрирован ли такой пользователь.
    /// </summary>
    public void SimulateVerify(string password) =>
        Derive(password, new byte[SaltSize], options.Value.PasswordIterations);

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, Algorithm, HashSize);
}
