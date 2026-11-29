using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController]
[Authorize]
[Route("api/staff")]
public class StaffController(HackForgeDbContext db) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private Task<bool> CanManage(int eventId, CancellationToken cancellation)
    {
        var admin = User.IsInRole("Administrator");
        return db.Hackathons.AnyAsync(x => x.Id == eventId && x.IsPublished &&
            (admin || x.OrganizerId == UserId || db.CoOrganizers.Any(co => co.HackathonId == x.Id && co.UserId == UserId)), cancellation);
    }

    [HttpGet("events/{eventId:int}/volunteers")]
    public async Task<IActionResult> Volunteers(int eventId, CancellationToken cancellation)
    {
        if (!await CanManage(eventId, cancellation)) return Forbid();
        return Ok(await db.CheckInVolunteers.Where(x => x.HackathonId == eventId)
            .Join(db.Users, x => x.UserId, user => user.Id, (assignment, user) => new { user.Id, user.FullName, user.Email })
            .OrderBy(x => x.FullName).ToListAsync(cancellation));
    }

    public record VolunteerInput([Required, EmailAddress, MaxLength(180)] string Email);

    [HttpPost("events/{eventId:int}/volunteers")]
    public async Task<IActionResult> AddVolunteer(int eventId, VolunteerInput input, CancellationToken cancellation)
    {
        if (!await CanManage(eventId, cancellation)) return Forbid();
        var email = input.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email, cancellation);
        if (user is null) return NotFound(new { message = "No HackForge account has that email address." });
        var key = new object[] { eventId, user.Id };
        if (await db.CheckInVolunteers.FindAsync(key, cancellation) is not null) return NoContent();

        var assignment = new CheckInVolunteer { HackathonId = eventId, UserId = user.Id };
        db.CheckInVolunteers.Add(assignment);
        try
        {
            await db.SaveChangesAsync(cancellation);
        }
        catch (DbUpdateException)
        {
            db.Entry(assignment).State = EntityState.Detached;
            if (await db.CheckInVolunteers.FindAsync(key, cancellation) is null) throw;
        }
        return NoContent();
    }

    [HttpDelete("events/{eventId:int}/volunteers/{userId:int}")]
    public async Task<IActionResult> RemoveVolunteer(int eventId, int userId, CancellationToken cancellation)
    {
        if (!await CanManage(eventId, cancellation)) return Forbid();
        await db.CheckInVolunteers.Where(x => x.HackathonId == eventId && x.UserId == userId)
            .ExecuteDeleteAsync(cancellation);
        return NoContent();
    }

    [HttpGet("judge/events")]
    [Authorize(Roles = "Judge")]
    public async Task<IActionResult> JudgingEvents(CancellationToken cancellation)
    {
        var userId = UserId;
        return Ok(await db.Hackathons.Where(x => x.IsPublished &&
            db.Judges.Any(judge => judge.UserId == userId && judge.HackathonId == x.Id))
            .OrderByDescending(x => x.StartDate)
            .Select(x => new { x.Id, x.Title }).ToListAsync(cancellation));
    }

    [HttpGet("judge/events/{eventId:int}/scorecards")]
    [Authorize(Roles = "Judge")]
    public async Task<IActionResult> Scorecards(int eventId, CancellationToken cancellation)
    {
        var assignment = await JudgeAssignment(eventId, cancellation);
        if (assignment is null) return Forbid();

        var criteria = await db.Criteria.Where(x => x.HackathonId == eventId)
            .OrderBy(x => x.Id).Select(x => new { x.Id, x.Name, x.MaxScore, x.Weight }).ToListAsync(cancellation);
        var entries = await db.Teams.Where(x => x.HackathonId == eventId)
            .GroupJoin(db.Projects, team => team.Id, project => project.TeamId, (team, projects) => new { team, projects })
            .SelectMany(x => x.projects.DefaultIfEmpty(), (x, project) => new
            {
                x.team.Id, x.team.Name, projectId = (int?)project!.Id, project = project.Title, status = project.Status
            })
            .OrderBy(x => x.Name).ToListAsync(cancellation);
        var projectIds = entries.Where(x => x.projectId.HasValue).Select(x => x.projectId!.Value).ToArray();
        var evaluations = await db.Judgings.AsNoTracking().Include(x => x.Scores)
            .Where(x => x.JudgeId == assignment.Id && projectIds.Contains(x.ProjectId))
            .OrderByDescending(x => x.Id).ToListAsync(cancellation);
        var saved = evaluations.DistinctBy(x => x.ProjectId).ToDictionary(x => x.ProjectId);
        return Ok(new
        {
            criteria,
            teams = entries.Select(entry =>
            {
                var evaluation = entry.projectId.HasValue ? saved.GetValueOrDefault(entry.projectId.Value) : null;
                return new
                {
                    entry.Id, entry.Name, entry.project, entry.status,
                    review = evaluation is null ? null : new
                    {
                        evaluation.Feedback,
                        scores = evaluation.Scores.ToDictionary(x => x.CriteriaId, x => x.Value)
                    }
                };
            })
        });
    }

    public record ScorecardInput([Required] Dictionary<int, decimal> Scores, [MaxLength(2000)] string? Feedback);

    [HttpPut("judge/events/{eventId:int}/scorecards/{teamId:int}")]
    [Authorize(Roles = "Judge")]
    public async Task<IActionResult> SaveScorecard(int eventId, int teamId, ScorecardInput input, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        var assignment = await JudgeAssignment(eventId, cancellation);
        if (assignment is null) return Forbid();

        var team = await db.Teams.SingleOrDefaultAsync(x => x.Id == teamId && x.HackathonId == eventId, cancellation);
        if (team is null) return NotFound();
        if (await db.TeamMembers.AnyAsync(x => x.TeamId == teamId && x.UserId == UserId, cancellation)) return Forbid();

        var criteria = await db.Criteria.Where(x => x.HackathonId == eventId).ToListAsync(cancellation);
        if (criteria.Count == 0 || input.Scores.Count != criteria.Count ||
            criteria.Any(x => !input.Scores.TryGetValue(x.Id, out var value) ||
                value < 0 || value > x.MaxScore || decimal.Round(value, 2) != value))
        {
            return BadRequest(new { message = "Enter a score within range for every section, using at most two decimal places." });
        }

        var project = await db.Projects.SingleOrDefaultAsync(x => x.TeamId == teamId, cancellation);
        if (project?.Status == "Draft")
            return Conflict(new { message = "This team has a draft project. Ask the team to submit it before scoring." });

        if (project is null)
        {
            project = new Project
            {
                TeamId = teamId, Title = team.Name + " presentation",
                Description = "Evaluated by a judge during the live presentation.",
                Status = "Submitted", SubmittedAt = DateTime.UtcNow
            };
            db.Projects.Add(project);
            await db.SaveChangesAsync(cancellation);
        }

        var record = await db.Judgings.Include(x => x.Scores)
            .Where(x => x.ProjectId == project.Id && x.JudgeId == assignment.Id)
            .OrderByDescending(x => x.Id).FirstOrDefaultAsync(cancellation);
        if (record is null)
        {
            record = new Judging { ProjectId = project.Id, JudgeId = assignment.Id };
            db.Judgings.Add(record);
        }
        record.Feedback = input.Feedback?.Trim() ?? "";
        var currentScores = record.Scores.ToDictionary(x => x.CriteriaId);
        foreach (var criterion in criteria)
        {
            if (currentScores.TryGetValue(criterion.Id, out var score)) score.Value = input.Scores[criterion.Id];
            else record.Scores.Add(new Score { CriteriaId = criterion.Id, Value = input.Scores[criterion.Id] });
        }

        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return Ok(new { weightedScore = criteria.Sum(x => input.Scores[x.Id] * x.Weight) });
    }

    private Task<Judge?> JudgeAssignment(int eventId, CancellationToken cancellation)
    {
        var userId = UserId;
        return db.Judges.Where(x => x.UserId == userId && x.HackathonId == eventId &&
            db.Hackathons.Any(eventRow => eventRow.Id == eventId && eventRow.IsPublished))
            .OrderBy(x => x.Id).FirstOrDefaultAsync(cancellation);
    }
}
