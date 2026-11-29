using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController, Route("api/hackathons/{eventId:int}/sponsor-prizes")]
public class SponsorPrizesController(HackForgeDbContext db) : ControllerBase
{
    private Task<bool> CanManage(int eventId, CancellationToken cancellation)
    {
        var id = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var admin = User.IsInRole("Administrator");
        return db.Hackathons.AnyAsync(x => x.Id == eventId && x.IsPublished &&
            (admin || x.OrganizerId == id || db.CoOrganizers.Any(co => co.HackathonId == eventId && co.UserId == id)), cancellation);
    }

    [HttpGet]
    public async Task<IActionResult> List(int eventId, CancellationToken cancellation)
    {
        if (!await db.Hackathons.AnyAsync(x => x.Id == eventId && x.IsPublished, cancellation)) return NotFound();
        return Ok(await db.SponsorPrizes.Where(x => x.HackathonId == eventId).OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id, x.Name, x.Sponsor, x.Challenge, x.ProjectId,
                winner = x.Project == null ? null : x.Project.Team!.Name
            }).ToListAsync(cancellation));
    }

    public record PrizeInput([Required, MaxLength(120)] string Name, [MaxLength(120)] string? Sponsor,
        [Required, MaxLength(1200)] string Challenge);

    [Authorize(Roles = "Organizer,Administrator"), HttpPost]
    public async Task<IActionResult> Create(int eventId, PrizeInput input, CancellationToken cancellation)
    {
        if (!await CanManage(eventId, cancellation)) return Forbid();
        var prize = new SponsorPrize
        {
            HackathonId = eventId, Name = input.Name.Trim(), Sponsor = input.Sponsor?.Trim() ?? "",
            Challenge = input.Challenge.Trim()
        };
        db.SponsorPrizes.Add(prize);
        await db.SaveChangesAsync(cancellation);
        return StatusCode(201, new { prize.Id });
    }

    public record AwardInput([Range(1, int.MaxValue)] int ProjectId);

    [Authorize(Roles = "Organizer,Administrator"), HttpPut("{prizeId:int}/winner")]
    public async Task<IActionResult> Award(int eventId, int prizeId, AwardInput input, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        if (!await CanManage(eventId, cancellation)) return Forbid();
        var prize = await db.SponsorPrizes.SingleOrDefaultAsync(x => x.Id == prizeId && x.HackathonId == eventId, cancellation);
        if (prize is null) return NotFound();
        if (!await db.Hackathons.AnyAsync(x => x.Id == eventId && x.EndDate <= DateTime.UtcNow, cancellation))
            return Conflict(new { message = "Winners can be published after the event ends." });
        if (!await db.Projects.AnyAsync(x => x.Id == input.ProjectId &&
            x.Team!.HackathonId == eventId && x.Status == "Submitted", cancellation))
            return BadRequest(new { message = "Choose a submitted project from this event." });

        prize.ProjectId = input.ProjectId;
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return NoContent();
    }
}
