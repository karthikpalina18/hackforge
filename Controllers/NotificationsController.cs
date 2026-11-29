using System.Security.Claims;
using HackForge.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController, Authorize, Route("api/account/notifications")]
public class NotificationsController(HackForgeDbContext db) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public record Preferences(bool EventAnnouncements);

    [HttpGet]
    public async Task<IActionResult> Read(CancellationToken cancellation)
    {
        Response.Headers.CacheControl = "no-store";
        var userId = UserId;
        var enabled = await db.Users.Where(x => x.Id == userId)
            .Select(x => x.EventAnnouncementsEnabled).SingleAsync(cancellation);
        if (!enabled) return Ok(new { eventAnnouncements = false, announcements = Array.Empty<object>() });

        var announcements = await db.Announcements.AsNoTracking()
            .Where(x => db.Registrations.Any(r => r.HackathonId == x.HackathonId && r.UserId == userId)
                && db.Hackathons.Any(h => h.Id == x.HackathonId && h.IsPublished))
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(30)
            .Select(x => new { x.Id, x.HackathonId, x.Title, x.Content, x.CreatedAt })
            .ToListAsync(cancellation);
        return Ok(new { eventAnnouncements = true, announcements });
    }

    [HttpPut]
    public async Task<IActionResult> Save(Preferences input, CancellationToken cancellation)
    {
        await db.Users.Where(x => x.Id == UserId)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.EventAnnouncementsEnabled, input.EventAnnouncements), cancellation);
        return NoContent();
    }
}
