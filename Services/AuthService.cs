using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace HackForge.Services;
public class AuthService(IConfiguration config, PasswordHasher<AppUser> hasher)
{
    public string Hash(AppUser user, string password) => hasher.HashPassword(user, password);
    public bool Verify(AppUser user, string password) => hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    public string Token(AppUser user)
    {
        var claims = new[]
        {
            new Claim("hf_session", user.SessionVersion.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role)
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(config["Jwt:Issuer"], config["Jwt:Audience"], claims, expires: DateTime.UtcNow.AddMinutes(int.Parse(config["Jwt:ExpiresMinutes"] ?? "720")), signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
