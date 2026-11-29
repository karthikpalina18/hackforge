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
[Route("api/auth/{provider:regex(^(google|github)$)}")]
public class GoogleAuthController(HackForgeDbContext db, AuthService auth, IConfiguration configuration) : ControllerBase
{
    private bool Enabled(string provider) => Request.IsHttps && (provider == "github"
        ? GitHubAuth.IsConfigured(configuration) : GoogleAuth.IsConfigured(configuration));

    [HttpGet("status")]
    public IActionResult Status(string provider) => Ok(new { enabled = Enabled(provider.ToLowerInvariant()) });

    [HttpGet]
    public IActionResult Begin(string provider)
    {
        provider = provider.ToLowerInvariant();
        if (!Enabled(provider))
            return Redirect("/google-sign-in.html?error=disabled&provider=" + provider);

        return Challenge(new AuthenticationProperties { RedirectUri = "/google-sign-in.html?provider=" + provider }, provider == "github" ? GitHubAuth.Scheme : GoogleAuth.Scheme);
    }

    public record FinishInput([MaxLength(1024)] string? Password);

    [HttpPost("session")]
    [EnableRateLimiting("google-finish")]
    public async Task<IActionResult> Finish(string provider, FinishInput input, CancellationToken cancellation)
    {
        Response.Headers.CacheControl = "no-store";
        provider = provider.ToLowerInvariant();
        if (!Enabled(provider)) return NotFound();
        var cookie = provider == "github" ? GitHubAuth.TemporaryCookie : GoogleAuth.TemporaryCookie;
        var authentication = await HttpContext.AuthenticateAsync(cookie);
        var subject = authentication.Principal?.FindFirstValue(provider == "github" ? GitHubAuth.SubjectClaim : GoogleAuth.SubjectClaim);
        var email = authentication.Principal?.FindFirstValue(ClaimTypes.Email);
        if (subject is null || email is null)
            return Unauthorized(new { message = "Your social sign-in expired. Start again from HackForge." });

        var identity = await db.GoogleIdentities.Include(x => x.User)
            .SingleOrDefaultAsync(x => x.Subject == subject && x.Provider == provider, cancellation);
        if (identity is not null) return await Complete(identity.User, cookie, provider, email, cancellation);

        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email, cancellation);
        if (user is not null)
        {
            if (await db.GoogleIdentities.AnyAsync(x => x.UserId == user.Id && x.Provider == provider, cancellation))
                return Conflict(new { message = "This HackForge account is already linked to another provider account." });
            if (input.Password is null)
                return Conflict(new { requiresPassword = true, message = "Enter your existing HackForge password once to link this provider account." });
            if (!auth.Verify(user, input.Password))
                return Unauthorized(new { requiresPassword = true, message = "The HackForge password was incorrect." });
        }
        else
        {
            var displayName = authentication.Principal?.FindFirstValue(ClaimTypes.Name)?.Trim();
            var name = string.IsNullOrWhiteSpace(displayName) ? email : displayName;
            user = new AppUser { FullName = name[..Math.Min(120, name.Length)], Email = email, Role = "Participant", EmailVerifiedAt = DateTime.UtcNow };
            user.PasswordHash = auth.Hash(user, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        }

        db.GoogleIdentities.Add(new GoogleIdentity { Subject = subject, User = user, Provider = provider });
        try
        {
            await db.SaveChangesAsync(cancellation);
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "Account information changed during sign-in. Please start social sign-in again." });
        }

        return await Complete(user, cookie, provider, email, cancellation);
    }

    private async Task<IActionResult> Complete(AppUser user, string cookie, string provider, string verifiedEmail, CancellationToken cancellation)
    {
        var adminEmail = configuration["Admin:VerifiedGoogleEmail"]?.Trim();
        if (provider == "google" && !string.IsNullOrEmpty(adminEmail) &&
            string.Equals(verifiedEmail, adminEmail, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(user.Email, adminEmail, StringComparison.OrdinalIgnoreCase) && user.Role != "Administrator")
        {
            await db.Users.Where(account => account.Id == user.Id && account.Role != "Administrator")
                .ExecuteUpdateAsync(update => update.SetProperty(account => account.Role, "Administrator")
                    .SetProperty(account => account.SessionVersion, account => account.SessionVersion + 1)
                    .SetProperty(account => account.EmailVerifiedAt, account => account.EmailVerifiedAt ?? DateTime.UtcNow),
                    cancellation);
            await db.Entry(user).ReloadAsync(cancellation);
        }
        await HttpContext.SignOutAsync(cookie);
        return Ok(new { token = auth.Token(user), user = new { user.Id, name = user.FullName, user.Email, user.Role } });
    }
}
