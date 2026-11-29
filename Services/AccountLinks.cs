using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace HackForge.Services;

public class AccountLinks(IConfiguration configuration)
{
    private byte[] Signature(int id, string email, string passwordHash, string purpose, long expires)
    {
        var key = Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!);
        var payload = Encoding.UTF8.GetBytes($"HackForge/account/{purpose}\n{id}\n{expires}\n{email}\n{passwordHash}");
        return HMACSHA256.HashData(key, payload);
    }

    public string Create(int id, string email, string passwordHash, string purpose, TimeSpan lifetime)
    {
        var expires = DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
        return $"{id}.{expires}.{WebEncoders.Base64UrlEncode(Signature(id, email, passwordHash, purpose, expires))}";
    }

    public static int UserId(string token) =>
        token.Length <= 120 && int.TryParse(token.Split('.')[0], out var id) ? id : 0;

    public bool Valid(string token, int id, string email, string passwordHash, string purpose)
    {
        if (token.Length > 120) return false;
        var parts = token.Split('.');
        if (parts.Length != 3 || UserId(token) != id || !long.TryParse(parts[1], out var expires) ||
            expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return false;
        try
        {
            return CryptographicOperations.FixedTimeEquals(WebEncoders.Base64UrlDecode(parts[2]),
                Signature(id, email, passwordHash, purpose, expires));
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
