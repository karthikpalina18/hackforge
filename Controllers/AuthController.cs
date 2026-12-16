using Microsoft.AspNetCore.RateLimiting;
using System.Net.Mail;
using HackForge.Data;
using HackForge.Models;
using HackForge.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;
[ApiController, Route("api/auth"), EnableRateLimiting("account-access")]
public class AuthController(HackForgeDbContext db, AuthService auth) : ControllerBase
{
    public record RegisterDto(string FullName, string Email, string Password, string? Role);
    public record LoginDto(string Email, string Password);
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterDto d)
    {
        var email = d.Email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(d.FullName) || d.FullName.Trim().Length > 120 || email.Length > 180 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email || !email.Contains('@') || d.Password.Length is < 8 or > 1024)
            return BadRequest(new { message = "Enter a name, valid email and password of at least 8 characters." });
        if (await db.Users.AnyAsync(x => x.Email == email))
            return Conflict(new { message = "Email already registered." });
        var role = (d.Role ?? "Participant").Equals("Organizer", StringComparison.OrdinalIgnoreCase) ? "Organizer" : "Participant";
        var u = new AppUser
        {
            FullName = d.FullName.Trim(),
            Email = email,
            Role = role
        };
        u.PasswordHash = auth.Hash(u, d.Password);
        db.Users.Add(u);
        await db.SaveChangesAsync();
        return Ok(new { token = auth.Token(u), user = new { id = u.Id, name = u.FullName, email = u.Email, role = u.Role } });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto d)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.Email == d.Email.Trim().ToLowerInvariant());
        if (u == null || !auth.Verify(u, d.Password))
            return Unauthorized(new { message = "Incorrect email or password." });
        return Ok(new { token = auth.Token(u), user = new { id = u.Id, name = u.FullName, email = u.Email, role = u.Role } });
    }
}
