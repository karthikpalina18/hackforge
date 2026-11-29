using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HackForge.Controllers;

[ApiController, Authorize, Route("api/users/me/links")]
public class ProfileLinksController(HackForgeDbContext db) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellation) =>
        Ok(await db.ProfileLinks.FindAsync([UserId], cancellation) ?? new ProfileLinks { UserId = UserId });

    public record LinksInput([MaxLength(500)] string? GitHubUrl, [MaxLength(500)] string? LinkedInUrl,
        [MaxLength(500)] string? AvatarUrl);

    [HttpPut]
    public async Task<IActionResult> Save(LinksInput input, CancellationToken cancellation)
    {
        if (!ValidLink(input.GitHubUrl, "github.com") || !ValidLink(input.LinkedInUrl, "linkedin.com") ||
            !ValidLink(input.AvatarUrl))
            return BadRequest(new { message = "Use HTTPS links and the official GitHub and LinkedIn domains." });

        var links = await db.ProfileLinks.FindAsync([UserId], cancellation);
        if (links is null)
        {
            links = new ProfileLinks { UserId = UserId };
            db.ProfileLinks.Add(links);
        }
        links.GitHubUrl = input.GitHubUrl?.Trim() ?? "";
        links.LinkedInUrl = input.LinkedInUrl?.Trim() ?? "";
        links.AvatarUrl = input.AvatarUrl?.Trim() ?? "";
        await db.SaveChangesAsync(cancellation);
        return Ok(links);
    }

    private static bool ValidLink(string? value, string? host = null)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var url) &&
            url.Scheme == "https" && string.IsNullOrEmpty(url.UserInfo) &&
            (host is null || url.Host.Equals(host, StringComparison.OrdinalIgnoreCase) ||
                url.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));
    }
}
