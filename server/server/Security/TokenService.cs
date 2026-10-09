using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace RoadFighter.Server.Security;

/// <summary>
/// Токены сессий: 256 бит случайных данных (base64url), выдаются при входе и проверяются
/// на каждом запросе. Хранятся в памяти — после перезапуска сервера нужно войти заново.
/// </summary>
internal sealed class TokenService(IOptions<SecurityOptions> options, TimeProvider time)
{
    private const int TokenBytes = 32;

    private readonly ConcurrentDictionary<string, TokenEntry> _tokens = new(StringComparer.Ordinal);

    public (string Token, DateTimeOffset ExpiresAt) Issue(long userId)
    {
        RemoveExpired();
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        var expiresAt = time.GetUtcNow() + options.Value.TokenLifetime;
        _tokens[token] = new TokenEntry(userId, expiresAt);
        return (token, expiresAt);
    }

    /// <summary>Id владельца токена или <c>null</c>, если токен неизвестен, отозван или истёк.</summary>
    public long? Validate(string token)
    {
        if (!_tokens.TryGetValue(token, out var entry))
        {
            return null;
        }

        if (entry.ExpiresAt <= time.GetUtcNow())
        {
            _tokens.TryRemove(token, out _);
            return null;
        }

        return entry.UserId;
    }

    public void Revoke(string token) => _tokens.TryRemove(token, out _);

    private void RemoveExpired()
    {
        var now = time.GetUtcNow();
        foreach (var (token, entry) in _tokens)
        {
            if (entry.ExpiresAt <= now)
            {
                _tokens.TryRemove(token, out _);
            }
        }
    }

    private sealed record TokenEntry(long UserId, DateTimeOffset ExpiresAt);
}
