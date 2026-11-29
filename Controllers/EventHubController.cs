using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController]
[Route("api/hackathons/{eventId:int}")]
public class EventHubController(HackForgeDbContext db) : ControllerBase
{
    public record DetailsInput(
        [Required, RegularExpression("Online|In person|Hybrid")] string Mode,
        [MaxLength(2000)] string? Tracks, [MaxLength(4000)] string? Schedule,
        [MaxLength(4000)] string? Rules, [MaxLength(2000)] string? Prizes,
        [MaxLength(4000)] string? Faq, [MaxLength(2000)] string? Sponsors,
        [Range(1, 100000)] int? RegistrationCapacity,
        [Range(1, 100)] int? TeamSizeLimit,
        DateTimeOffset? SubmissionDeadline,
        bool AllowLateSubmissions);

    [HttpGet("hub")]
    public async Task<IActionResult> Hub(int eventId, CancellationToken cancellation)
    {
        var ev = await db.Hackathons.Where(x => x.Id == eventId && x.IsPublished)
            .Select(x => new { x.Id, x.Title, x.Description, x.Location, x.Category, x.StartDate, x.EndDate, x.RegistrationDeadline })
            .SingleOrDefaultAsync(cancellation);
        if (ev is null) return NotFound();
        var options = await db.EventOptions.FindAsync([eventId], cancellation);
        var announcements = await db.Announcements.Where(x => x.HackathonId == eventId)
            .OrderByDescending(x => x.CreatedAt).Take(30)
            .Select(x => new { x.Title, x.Content, x.CreatedAt }).ToListAsync(cancellation);
        return Ok(new { hackathon = ev, options, announcements });
    }

    [Authorize]
    [HttpPut("hub")]
    public async Task<IActionResult> Save(int eventId, DetailsInput input, CancellationToken cancellation)
    {
        if (!await CanManage(eventId, cancellation)) return Forbid();
        var ev = await db.Hackathons.FindAsync([eventId], cancellation);
        if (input.SubmissionDeadline is { } deadline && deadline.UtcDateTime < ev!.StartDate)
            return BadRequest(new { message = "The submission deadline must be on or after the event start." });

        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        var existing = await db.EventOptions.FindAsync([eventId], cancellation);
        if (existing is null)
        {
            existing = new EventOptions { HackathonId = eventId };
            db.EventOptions.Add(existing);
        }
        existing.Mode = input.Mode;
        existing.Tracks = input.Tracks?.Trim() ?? "";
        existing.Schedule = input.Schedule?.Trim() ?? "";
        existing.Rules = input.Rules?.Trim() ?? "";
        existing.Prizes = input.Prizes?.Trim() ?? "";
        existing.Faq = input.Faq?.Trim() ?? "";
        existing.Sponsors = input.Sponsors?.Trim() ?? "";
        existing.RegistrationCapacity = input.RegistrationCapacity;
        existing.TeamSizeLimit = input.TeamSizeLimit;
        existing.SubmissionDeadline = input.SubmissionDeadline?.UtcDateTime;
        existing.AllowLateSubmissions = input.AllowLateSubmissions;
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return Ok(existing);
    }

    [Authorize]
    [HttpGet("organizer-summary")]
    public async Task<IActionResult> Summary(int eventId, CancellationToken cancellation)
    {
        if (!await CanManage(eventId, cancellation)) return Forbid();
        return Ok(new
        {
            registrations = await db.Registrations.CountAsync(x => x.HackathonId == eventId, cancellation),
            checkedIn = await db.Registrations.CountAsync(x => x.HackathonId == eventId && x.CheckedInAt != null, cancellation),
            waitlisted = await db.EventWaitlist.CountAsync(x => x.HackathonId == eventId, cancellation),
            teams = await db.Teams.CountAsync(x => x.HackathonId == eventId, cancellation),
            submissions = await db.Projects.CountAsync(x => x.Team!.HackathonId == eventId && x.Status == "Submitted", cancellation)
        });
    }

    [Authorize]
    [HttpGet("attendance.csv")]
    public async Task<IActionResult> Attendance(int eventId, CancellationToken cancellation)
    {
        if (!await CanManage(eventId, cancellation)) return Forbid();
        var rows = await db.Registrations.Where(x => x.HackathonId == eventId)
            .OrderBy(x => x.User.FullName).ThenBy(x => x.UserId)
            .Select(x => new { x.User.FullName, x.User.Email, x.RegisteredAt, x.CheckedInAt }).ToListAsync(cancellation);

        var csv = new StringBuilder("Name,Email,Registered at UTC,Checked in at UTC\r\n");
        foreach (var row in rows)
        {
            static string Timestamp(DateTime date) =>
                DateTime.SpecifyKind(date, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);
            csv.AppendJoin(',', Cell(row.FullName), Cell(row.Email), Timestamp(row.RegisteredAt),
                row.CheckedInAt.HasValue ? Timestamp(row.CheckedInAt.Value) : "").Append("\r\n");
        }
        Response.Headers.CacheControl = "no-store";
        return File(Encoding.UTF8.GetBytes("\uFEFF" + csv), "text/csv; charset=utf-8", $"hackforge-event-{eventId}-attendance.csv");
    }

    private static string Cell(string input)
    {
        var first = input.TrimStart().FirstOrDefault();
        if (first is '=' or '+' or '-' or '@' || input.StartsWith('\t') || input.StartsWith('\r') || input.StartsWith('\n'))
            input = "'" + input;
        return "\"" + input.Replace("\"", "\"\"") + "\"";
    }

    private Task<bool> CanManage(int eventId, CancellationToken cancellation)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var admin = User.IsInRole("Administrator");
        return db.Hackathons.AnyAsync(x => x.Id == eventId && x.IsPublished && (admin || x.OrganizerId == userId || db.CoOrganizers.Any(co => co.HackathonId == x.Id && co.UserId == userId)), cancellation);
    }
}
