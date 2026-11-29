using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using HackForge.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController, Route("api/account"), EnableRateLimiting("account-access")]
public class AccountController(HackForgeDbContext db, AuthService auth, AccountLinks links, PassMail mail,
    IConfiguration configuration, IWebHostEnvironment environment, ILogger<AccountController> logger) : ControllerBase
{
    public record EmailRequest(string Email);
    public record TokenRequest(string Token);
    public record ResetRequest(string Token, string Password);

    [HttpPost("request-reset")]
    public async Task<IActionResult> RequestReset(EmailRequest input, CancellationToken cancellation)
    {
        var email = input.Email.Trim().ToLowerInvariant();
        var user = email.Length <= 180
            ? await db.Users.SingleOrDefaultAsync(x => x.Email == email, cancellation)
            : null;
        if (user is not null)
            await SendLink(user, "reset", "Reset your HackForge password", TimeSpan.FromMinutes(30), cancellation);

        return Ok(new { message = "If the account exists, check your inbox for a reset link." });
    }

    [Authorize, HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken cancellation)
    {
        var user = await CurrentUser(cancellation);
        return user is null ? Unauthorized() : Ok(new { emailVerified = user.EmailVerifiedAt != null });
    }

    [Authorize, HttpPost("request-verification")]
    public async Task<IActionResult> RequestVerification(CancellationToken cancellation)
    {
        var user = await CurrentUser(cancellation);
        if (user is null) return Unauthorized();
        if (user.EmailVerifiedAt is not null) return Ok(new { message = "Your email is already verified." });
        if (!await SendLink(user, "verify", "Verify your HackForge email", TimeSpan.FromHours(24), cancellation))
            return StatusCode(503, new { message = "Email delivery is unavailable. Try again later." });
        return Ok(new { message = "Check your inbox for a verification link." });
    }

    [HttpPost("verify")]
    public async Task<IActionResult> Verify(TokenRequest input, CancellationToken cancellation)
    {
        var user = await TokenUser(input.Token, "verify", cancellation);
        if (user is null) return InvalidLink();
        await db.Users.Where(x => x.Id == user.Id && x.PasswordHash == user.PasswordHash && x.EmailVerifiedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.EmailVerifiedAt, DateTime.UtcNow), cancellation);
        return Ok(new { message = "Your email is verified." });
    }

    [HttpPost("reset")]
    public async Task<IActionResult> Reset(ResetRequest input, CancellationToken cancellation)
    {
        if (input.Password.Length is < 8 or > 1024)
            return BadRequest(new { message = "Enter a password between 8 and 1024 characters." });

        var user = await TokenUser(input.Token, "reset", cancellation);
        if (user is null) return InvalidLink();
        var newHash = auth.Hash(user, input.Password);
        var changed = await db.Users.Where(x => x.Id == user.Id && x.PasswordHash == user.PasswordHash)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.PasswordHash, newHash)
                .SetProperty(x => x.SessionVersion, x => x.SessionVersion + 1), cancellation);

        return changed == 1 ? Ok(new { message = "Password updated. Sign in with your new password." }) : InvalidLink();
    }

    private async Task<AppUser?> CurrentUser(CancellationToken cancellation) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? await db.Users.FindAsync([id], cancellation) : null;

    private async Task<AppUser?> TokenUser(string token, string purpose, CancellationToken cancellation)
    {
        var id = AccountLinks.UserId(token);
        var user = id > 0 ? await db.Users.FindAsync([id], cancellation) : null;
        return user is not null && links.Valid(token, id, user.Email, user.PasswordHash, purpose) ? user : null;
    }

    private IActionResult InvalidLink() => BadRequest(new { message = "This link is invalid or expired. Request a new one." });

    private async Task<bool> SendLink(AppUser user, string purpose, string subject, TimeSpan lifetime, CancellationToken cancellation)
    {
        var origin = configuration["Account:PublicOrigin"];
        if (environment.IsDevelopment() && string.IsNullOrWhiteSpace(origin))
            origin = $"{Request.Scheme}://{Request.Host}";
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(environment.IsDevelopment() && uri.IsLoopback)))
            return false;

        var token = links.Create(user.Id, user.Email, user.PasswordHash, purpose, lifetime);
        var link = new Uri(uri, "/account.html#" + purpose + "=" + token);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            return await mail.SendText(user.Email, subject,
                $"Open this link to continue:\n\n{link}\n\nIf you did not request this, you can ignore this email.", timeout.Token)
                is "sent" or "captured";
        }
        catch (Exception exception) when (exception is System.Net.Mail.SmtpException or HttpRequestException
            or InvalidOperationException or OperationCanceledException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            logger.LogWarning("Account email delivery failed ({FailureType}).", exception.GetType().Name);
            return false;
        }
    }
}
