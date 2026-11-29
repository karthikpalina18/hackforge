using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController, Authorize(Roles = "Organizer,Administrator"), Route("api/hackathons/{eventId:int}/co-organizers")]
public class CoOrganizersController(HackForgeDbContext db) : ControllerBase
{
    private Task<bool> IsOwner(int eventId, CancellationToken cancellation)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var admin = User.IsInRole("Administrator");
        return db.Hackathons.AnyAsync(x => x.Id == eventId && x.IsPublished && (admin || x.OrganizerId == userId), cancellation);
    }

    [HttpGet]
    public async Task<IActionResult> List(int eventId, CancellationToken cancellation)
    {
        if (!await IsOwner(eventId, cancellation)) return Forbid();
        return Ok(await db.Users.Where(user =>
            db.CoOrganizers.Any(x => x.HackathonId == eventId && x.UserId == user.Id))
            .OrderBy(user => user.FullName).Select(user => new { user.Id, user.FullName, user.Email })
            .ToListAsync(cancellation));
    }

    public record AddInput([EmailAddress, MaxLength(180)] string Email);

    [HttpPost]
    public async Task<IActionResult> Add(int eventId, AddInput input, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        if (!await IsOwner(eventId, cancellation)) return Forbid();
        var email = input.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email && x.Role == "Organizer", cancellation);
        if (user is null) return NotFound(new { message = "No Organizer account matches that email." });
        if (await db.Hackathons.AnyAsync(x => x.Id == eventId && x.OrganizerId == user.Id, cancellation))
            return Conflict(new { message = "This account already owns the event." });

        if (!await db.CoOrganizers.AnyAsync(x => x.HackathonId == eventId && x.UserId == user.Id, cancellation))
        {
            db.CoOrganizers.Add(new CoOrganizer { HackathonId = eventId, UserId = user.Id });
            await db.SaveChangesAsync(cancellation);
        }
        await transaction.CommitAsync(cancellation);
        return NoContent();
    }

    [HttpDelete("{userId:int}")]
    public async Task<IActionResult> Remove(int eventId, int userId, CancellationToken cancellation)
    {
        if (!await IsOwner(eventId, cancellation)) return Forbid();
        await db.CoOrganizers.Where(x => x.HackathonId == eventId && x.UserId == userId)
            .ExecuteDeleteAsync(cancellation);
        return NoContent();
    }
}
