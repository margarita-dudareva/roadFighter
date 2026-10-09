using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoadFighter.Server.Security;

namespace RoadFighter.Server.Tests;

/// <summary>Юнит-тесты криптографии (без БД и сети).</summary>
public class SecurityTests
{
    private static readonly SecurityOptions Options = new()
    {
        EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        LoginHashKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        PasswordIterations = 1_000,
        TokenLifetime = TimeSpan.FromHours(1),
    };

    [Fact]
    public void PasswordHasher_UsesUniqueSaltAndVerifies()
    {
        var hasher = new PasswordHasher(Microsoft.Extensions.Options.Options.Create(Options));

        var first = hasher.Hash("correct horse");
        var second = hasher.Hash("correct horse");

        Assert.NotEqual(first.Salt, second.Salt);
        Assert.NotEqual(first.Hash, second.Hash); // одинаковый пароль — разные хэши
        Assert.True(hasher.Verify("correct horse", first.Hash, first.Salt, first.Iterations));
        Assert.False(hasher.Verify("wrong horse", first.Hash, first.Salt, first.Iterations));
    }

    [Fact]
    public void LoginProtector_EncryptsWithRandomNonceAndDecrypts()
    {
        var protector = CreateProtector();

        var first = protector.Encrypt("Алиса_42");
        var second = protector.Encrypt("Алиса_42");

        Assert.NotEqual(first, second);
        Assert.Equal("Алиса_42", protector.Decrypt(first));
        Assert.DoesNotContain(Convert.ToHexString(Encoding.UTF8.GetBytes("Алиса_42")), Convert.ToHexString(first), StringComparison.Ordinal);
    }

    [Fact]
    public void LoginProtector_DetectsTampering()
    {
        var protector = CreateProtector();
        var data = protector.Encrypt("alice");
        data[^1] ^= 0xFF;

        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(data));
    }

    [Fact]
    public void LoginProtector_LookupHashIgnoresCaseAndSpaces()
    {
        var protector = CreateProtector();

        Assert.Equal(protector.ComputeLookupHash("Alice"), protector.ComputeLookupHash("  aLICE "));
        Assert.NotEqual(protector.ComputeLookupHash("alice"), protector.ComputeLookupHash("alice2"));

        // С другим ключом хэш другой — без ключа сервера логин не подобрать по словарю.
        Assert.NotEqual(protector.ComputeLookupHash("alice"), CreateProtector().ComputeLookupHash("alice"));
    }

    [Fact]
    public void TokenService_IssuesValidatesExpiresAndRevokes()
    {
        var time = new ManualTimeProvider();
        var tokens = new TokenService(Microsoft.Extensions.Options.Options.Create(Options), time);

        var (token, _) = tokens.Issue(42);
        var (other, _) = tokens.Issue(42);
        Assert.NotEqual(token, other);
        Assert.Equal(42, tokens.Validate(token));
        Assert.Null(tokens.Validate("forged"));

        tokens.Revoke(other);
        Assert.Null(tokens.Validate(other));

        time.Advance(TimeSpan.FromHours(2));
        Assert.Null(tokens.Validate(token));
    }

    private static LoginProtector CreateProtector()
    {
        var options = new SecurityOptions
        {
            EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            LoginHashKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        };
        return new LoginProtector(new ServerKeys(Microsoft.Extensions.Options.Options.Create(options), NullLogger<ServerKeys>.Instance));
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
