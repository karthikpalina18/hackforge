using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController, Authorize, Route("api/teams/{teamId:int}/discussion")]
public class TeamDiscussionController(HackForgeDbContext db) : ControllerBase
{
    private int Me => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private IQueryable<TeamMember> Membership(int teamId) =>
        db.TeamMembers.Where(x => x.TeamId == teamId && x.UserId == Me);

    public record PostInput([MaxLength(1600)] string? Body, [MaxLength(500)] string? ResourceUrl);

    [HttpGet]
    public async Task<IActionResult> List(int teamId, [FromQuery] int? before, CancellationToken cancellation)
    {
        if (!await Membership(teamId).AnyAsync(cancellation)) return Forbid();
        var query = db.TeamPosts.Where(x => x.TeamId == teamId && Membership(teamId).Any());
        if (before is int cursor) query = query.Where(x => x.Id < cursor);
        var posts = await query.OrderByDescending(x => x.Id).Take(51)
            .Select(x => new { x.Id, x.Body, x.ResourceUrl, x.CreatedAt, author = x.Author!.FullName, mine = x.AuthorId == Me })
            .ToListAsync(cancellation);
        return Ok(new { posts = posts.Take(50), next = posts.Count > 50 ? (int?)posts[49].Id : null });
    }

    [HttpPost]
    public async Task<IActionResult> Post(int teamId, PostInput input, CancellationToken cancellation)
    {
        var body = input.Body?.Trim() ?? "";
        var resource = input.ResourceUrl?.Trim() ?? "";
        if (body.Length == 0 && resource.Length == 0)
            return BadRequest(new { message = "Enter a message or add a resource link." });
        if (resource.Length != 0 && (!Uri.TryCreate(resource, UriKind.Absolute, out var url) ||
            url.Scheme != "https" || url.UserInfo.Length != 0))
            return BadRequest(new { message = "Use an HTTPS resource link." });

        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        if (!await Membership(teamId).AnyAsync(cancellation)) return Forbid();
        var post = new TeamPost { TeamId = teamId, AuthorId = Me, Body = body, ResourceUrl = resource };
        db.TeamPosts.Add(post);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return StatusCode(201, new { post.Id });
    }

    [HttpDelete("{postId:int}")]
    public async Task<IActionResult> Remove(int teamId, int postId, CancellationToken cancellation)
    {
        if (!await Membership(teamId).AnyAsync(cancellation)) return Forbid();
        var deleted = await db.TeamPosts
            .Where(x => x.TeamId == teamId && x.Id == postId &&
                Membership(teamId).Any(m => m.Role == "Leader" || x.AuthorId == Me))
            .ExecuteDeleteAsync(cancellation);
        return deleted == 1 ? NoContent() : NotFound();
    }
}
