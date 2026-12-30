using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Smartclean.infrastructure.Services.EmailAgent;

public sealed class AgentProtection(IConfiguration configuration)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private byte[] Key()
    {
        var encoded = configuration["EmailAgent:EncryptionKey"];
        if (string.IsNullOrWhiteSpace(encoded))
            throw new InvalidOperationException("Email agent encryption key missing.");
        var key = Convert.FromBase64String(encoded);
        if (key.Length != 32)
            throw new InvalidOperationException("Email agent encryption key must be 32 bytes.");
        return key;
    }

    public byte[] Seal<T>(Guid id, string field, T value) => Protect(id, field, JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));

    public T Open<T>(Guid id, string field, byte[] payload) =>
        JsonSerializer.Deserialize<T>(Unprotect(id, field, payload), JsonOptions)
        ?? throw new CryptographicException("Invalid encrypted email payload.");

    public byte[] Protect(Guid id, string field, byte[] value)
    {
        var key = Key();
        try
        {
            var result = new byte[1 + 12 + 16 + value.Length];
            result[0] = 1;
            RandomNumberGenerator.Fill(result.AsSpan(1, 12));
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(result.AsSpan(1, 12), value, result.AsSpan(29), result.AsSpan(13, 16),
                Encoding.UTF8.GetBytes($"{id:N}:{field}"));
            return result;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    public byte[] Unprotect(Guid id, string field, byte[] payload)
    {
        if (payload.Length < 29 || payload[0] != 1)
            throw new CryptographicException("Invalid encrypted email payload.");
        var key = Key();
        try
        {
            var result = new byte[payload.Length - 29];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(payload.AsSpan(1, 12), payload.AsSpan(29), payload.AsSpan(13, 16), result,
                Encoding.UTF8.GetBytes($"{id:N}:{field}"));
            return result;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
