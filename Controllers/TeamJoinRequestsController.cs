using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController, Authorize, Route("api/teams/{teamId:int}/join-requests")]
public class TeamJoinRequestsController(HackForgeDbContext db) : ControllerBase
{
    private const string Requested = "Requested";
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost, Authorize(Roles = "Participant"), EnableRateLimiting("account-access")]
    public async Task<IActionResult> RequestJoin(int teamId, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        var team = await db.Teams.Include(x => x.Hackathon).Include(x => x.Members)
            .SingleOrDefaultAsync(x => x.Id == teamId && x.Hackathon!.IsPublished, cancellation);
        if (team is null) return NotFound();
        if (team.Members.Any(x => x.UserId == UserId)) return Conflict(new { message = "You already belong to this team." });
        if (team.Hackathon!.EndDate <= DateTime.UtcNow) return Conflict(new { message = "This event has ended." });
        var request = await db.TeamInvitations.FirstOrDefaultAsync(x => x.TeamId == teamId &&
            x.InvitedUserId == UserId && x.Status == Requested, cancellation);
        if (request is not null) return Ok(new { request.Id, request.Status });
        request = new TeamInvitation { TeamId = teamId, InvitedUserId = UserId, InvitedById = UserId, Status = Requested };
        db.TeamInvitations.Add(request);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return StatusCode(201, new { request.Id, request.Status });
    }

    [HttpGet]
    public async Task<IActionResult> List(int teamId, CancellationToken cancellation)
    {
        if (!await db.Teams.AnyAsync(x => x.Id == teamId && x.CreatedById == UserId, cancellation)) return Forbid();
        var pending = await db.TeamInvitations.Where(x => x.TeamId == teamId && x.Status == Requested)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Take(100)
            .Select(x => new { x.Id, name = x.InvitedUser!.FullName, x.CreatedAt }).ToListAsync(cancellation);
        return Ok(pending);
    }

    public record Decision(bool Approve);

    [HttpPut("{requestId:int}")]
    public async Task<IActionResult> Decide(int teamId, int requestId, Decision input, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        var team = await db.Teams.Include(x => x.Hackathon).Include(x => x.Members)
            .SingleOrDefaultAsync(x => x.Id == teamId && x.CreatedById == UserId, cancellation);
        if (team is null) return Forbid();
        var request = await db.TeamInvitations.SingleOrDefaultAsync(x =>
            x.Id == requestId && x.TeamId == teamId && x.Status == Requested, cancellation);
        if (request is null) return NotFound();

        if (input.Approve && !team.Members.Any(x => x.UserId == request.InvitedUserId))
        {
            if (!team.Hackathon!.IsPublished || team.Hackathon.EndDate <= DateTime.UtcNow)
                return Conflict(new { message = "This event is closed." });
            var options = await db.EventOptions.FindAsync([team.HackathonId], cancellation);
            if (options?.TeamSizeLimit is int limit && team.Members.Count >= limit)
                return Conflict(new { message = "This team is full." });
            team.Members.Add(new TeamMember { UserId = request.InvitedUserId });
        }

        request.Status = input.Approve ? "RequestApproved" : "RequestDeclined";
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return NoContent();
    }
}
