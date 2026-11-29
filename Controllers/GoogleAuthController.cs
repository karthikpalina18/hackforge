using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using HackForge.Data;
using HackForge.Models;
using HackForge.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController]
[Route("api/auth/google")]
public class GoogleAuthController(HackForgeDbContext db, AuthService auth, IConfiguration configuration) : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Status() => Ok(new { enabled = Request.IsHttps && GoogleAuth.IsConfigured(configuration) });

    [HttpGet]
    public IActionResult Begin()
    {
        if (!Request.IsHttps || !GoogleAuth.IsConfigured(configuration))
            return Redirect("/google-sign-in.html?error=disabled");

        return Challenge(new AuthenticationProperties { RedirectUri = "/google-sign-in.html" }, GoogleAuth.Scheme);
    }

    public record FinishInput([MaxLength(1024)] string? Password);

    [HttpPost("session")]
    [EnableRateLimiting("google-finish")]
    public async Task<IActionResult> Finish(FinishInput input, CancellationToken cancellation)
    {
        Response.Headers.CacheControl = "no-store";
        if (!Request.IsHttps || !GoogleAuth.IsConfigured(configuration)) return NotFound();
        var authentication = await HttpContext.AuthenticateAsync(GoogleAuth.TemporaryCookie);
        var subject = authentication.Principal?.FindFirstValue(GoogleAuth.SubjectClaim);
        var email = authentication.Principal?.FindFirstValue(ClaimTypes.Email);
        if (subject is null || email is null)
            return Unauthorized(new { message = "Your Google sign-in expired. Start again from HackForge." });

        var identity = await db.GoogleIdentities.Include(x => x.User)
            .SingleOrDefaultAsync(x => x.Subject == subject, cancellation);
        if (identity is not null) return await Complete(identity.User);

        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email, cancellation);
        if (user is not null)
        {
            if (await db.GoogleIdentities.AnyAsync(x => x.UserId == user.Id, cancellation))
                return Conflict(new { message = "This HackForge account is already linked to another Google account." });
            if (input.Password is null)
                return Conflict(new { requiresPassword = true, message = "Enter your existing HackForge password once to link this Google account." });
            if (!auth.Verify(user, input.Password))
                return Unauthorized(new { requiresPassword = true, message = "The HackForge password was incorrect." });
        }
        else
        {
            var displayName = authentication.Principal?.FindFirstValue(ClaimTypes.Name)?.Trim();
            var name = string.IsNullOrWhiteSpace(displayName) ? email : displayName;
            user = new AppUser { FullName = name[..Math.Min(120, name.Length)], Email = email, Role = "Participant" };
            user.PasswordHash = auth.Hash(user, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        }

        db.GoogleIdentities.Add(new GoogleIdentity { Subject = subject, User = user });
        try
        {
            await db.SaveChangesAsync(cancellation);
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "Account information changed during sign-in. Please start Google sign-in again." });
        }

        return await Complete(user);
    }

    private async Task<IActionResult> Complete(AppUser user)
    {
        await HttpContext.SignOutAsync(GoogleAuth.TemporaryCookie);
        return Ok(new { token = auth.Token(user), user = new { user.Id, name = user.FullName, user.Email, user.Role } });
    }
}
