using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using HackForge.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController, Authorize, Route("api/teams/{teamId:int}/invite-link")]
public class TeamInviteLinkController(HackForgeDbContext db, AccountLinks signer) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost]
    public async Task<IActionResult> Create(int teamId, CancellationToken cancellation)
    {
        var team = await db.Teams.Where(x => x.Id == teamId && x.Hackathon!.IsPublished)
            .Select(x => new { x.CreatedById, x.Hackathon!.EndDate }).SingleOrDefaultAsync(cancellation);
        if (team is null) return NotFound();
        if (team.CreatedById != UserId) return Forbid();
        if (team.EndDate <= DateTime.UtcNow)
            return Conflict(new { message = "This event has ended." });

        var leader = await db.Users.FindAsync([UserId], cancellation);
        if (leader is null) return Unauthorized();
        var token = signer.Create(leader.Id, leader.Email, leader.PasswordHash, Purpose(teamId), TimeSpan.FromHours(48));
        return Ok(new { path = "/#join-team=" + teamId + "." + token });
    }

    public record AcceptInput(string Token);

    [HttpPost("accept"), Authorize(Roles = "Participant"), EnableRateLimiting("account-access")]
    public async Task<IActionResult> Accept(int teamId, AcceptInput input, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        var team = await db.Teams.Include(x => x.Hackathon).Include(x => x.CreatedBy).Include(x => x.Members)
            .SingleOrDefaultAsync(x => x.Id == teamId && x.Hackathon!.IsPublished, cancellation);
        if (team?.CreatedBy is not { } leader ||
            !signer.Valid(input.Token, leader.Id, leader.Email, leader.PasswordHash, Purpose(teamId)))
            return BadRequest(new { message = "This team invitation link is invalid or expired." });

        if (team.Members.Any(x => x.UserId == UserId))
            return Ok(new { team.Name });

        if (team.Hackathon!.EndDate <= DateTime.UtcNow)
            return Conflict(new { message = "This event has ended." });

        var options = await db.EventOptions.FindAsync([team.HackathonId], cancellation);
        if (options?.TeamSizeLimit is int limit && team.Members.Count >= limit)
            return Conflict(new { message = "This team is full." });

        team.Members.Add(new TeamMember { UserId = UserId });
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return Ok(new { team.Name });
    }

    private static string Purpose(int teamId) => "team-invite/" + teamId;
}
