using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController, Authorize, Route("api/hackathons/{eventId:int}/questions")]
public class EventQuestionsController(HackForgeDbContext db) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private async Task<(bool Staff, bool Registered)> Access(int eventId, CancellationToken cancellation)
    {
        var userId = UserId;
        var admin = User.IsInRole("Administrator");
        var result = await db.Hackathons.Where(x => x.Id == eventId && x.IsPublished)
            .Select(x => new
            {
                Staff = admin || x.OrganizerId == userId ||
                    db.CoOrganizers.Any(c => c.HackathonId == eventId && c.UserId == userId),
                Registered = db.Registrations.Any(r => r.HackathonId == eventId && r.UserId == userId)
            }).SingleOrDefaultAsync(cancellation);
        return result is null ? (false, false) : (result.Staff, result.Registered);
    }

    [HttpGet]
    public async Task<IActionResult> List(int eventId, [FromQuery] int? before, CancellationToken cancellation)
    {
        var access = await Access(eventId, cancellation);
        if (!access.Staff && !access.Registered) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var query = db.EventQuestions.AsNoTracking().Where(x => x.HackathonId == eventId);
        if (before is int cursor) query = query.Where(x => x.Id < cursor);
        var userId = UserId;
        var canManage = access.Staff;
        var rows = await query.OrderByDescending(x => x.Id).Take(41)
            .Select(x => new { x.Id, x.Question, x.Answer, x.CreatedAt, canRemove = canManage || x.AuthorId == userId }).ToListAsync(cancellation);
        return Ok(new { canAnswer = access.Staff, items = rows.Take(40), next = rows.Count > 40 ? (int?)rows[39].Id : null });
    }

    public record AskInput([Required, MaxLength(600)] string Question);

    [HttpPost]
    public async Task<IActionResult> Ask(int eventId, AskInput input, CancellationToken cancellation)
    {
        var access = await Access(eventId, cancellation);
        if (!access.Staff && !access.Registered) return Forbid();
        var question = new EventQuestion { HackathonId = eventId, AuthorId = UserId, Question = input.Question.Trim() };
        db.EventQuestions.Add(question);
        await db.SaveChangesAsync(cancellation);
        return StatusCode(201, new { question.Id });
    }

    public record AnswerInput([Required, MaxLength(1500)] string Answer);

    [HttpPut("{questionId:int}/answer")]
    public async Task<IActionResult> Answer(int eventId, int questionId, AnswerInput input, CancellationToken cancellation)
    {
        if (!(await Access(eventId, cancellation)).Staff) return Forbid();
        var matched = await db.EventQuestions.Where(x => x.HackathonId == eventId && x.Id == questionId)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Answer, input.Answer.Trim()), cancellation);
        return matched == 1 ? NoContent() : NotFound();
    }

    [HttpDelete("{questionId:int}")]
    public async Task<IActionResult> Remove(int eventId, int questionId, CancellationToken cancellation)
    {
        var access = await Access(eventId, cancellation);
        if (!access.Staff && !access.Registered) return Forbid();
        var userId = UserId;
        var matched = await db.EventQuestions.Where(x => x.HackathonId == eventId && x.Id == questionId &&
            (access.Staff || x.AuthorId == userId)).ExecuteDeleteAsync(cancellation);
        return matched == 1 ? NoContent() : NotFound();
    }
}
