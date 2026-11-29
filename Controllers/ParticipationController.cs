using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using HackForge.Data;
using HackForge.Models;
using HackForge.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class ParticipationController(HackForgeDbContext db, PassMail mail, ILogger<ParticipationController> logger)
    : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("registrations/me")]
    public async Task<IActionResult> MyPasses(CancellationToken cancellation)
    {
        Response.Headers.CacheControl = "no-store";
        var rows = await db.Registrations.Where(x => x.UserId == UserId)
            .OrderBy(x => x.Hackathon.StartDate)
            .Select(x => new { x.HackathonId, x.Hackathon.Title, x.Hackathon.Location, x.Hackathon.StartDate, x.Hackathon.EndDate, x.Code, x.CheckedInAt })
            .ToListAsync(cancellation);
        return Ok(rows);
    }

    public record FormInput(string[]? Answers, string[]? Questions = null);
    public record Answer(string Question, string Value);

    [HttpPost("hackathons/{id:int}/register")]
    public async Task<IActionResult> Register(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] FormInput? input, CancellationToken cancellation)
    {
        var userId = UserId;
        Hackathon? hackathon;
        Registration pass;
        await using (var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation))
        {
            if (await db.Registrations.FindAsync([id, userId], cancellation) is not null)
                return Ok(new { created = false });

            hackathon = await db.Hackathons.SingleOrDefaultAsync(x => x.Id == id && x.IsPublished, cancellation);
            if (hackathon is null) return NotFound();
            if (hackathon.RegistrationDeadline < DateTime.UtcNow)
                return Conflict(new { message = "Registration is closed." });

            var policy = await db.RegistrationPolicies.FindAsync([id], cancellation);
            var application = await db.RegistrationApplications.FindAsync([id, userId], cancellation);
            if (application?.Status == "Pending")
                return StatusCode(202, new { pending = true, message = "Your application is awaiting organizer review." });
            if (application?.Status == "Declined")
                return Conflict(new { message = "Your application was declined." });

            var questions = policy?.QuestionList() ?? [];
            if ((questions.Length != 0 || input?.Questions?.Length > 0) &&
                (input?.Questions is null || !questions.SequenceEqual(input.Questions, StringComparer.Ordinal)))
                return Conflict(new { message = "The registration form changed. Open it again to see the current questions." });
            var answers = input?.Answers ?? [];
            if (answers.Length != questions.Length || answers.Any(answer => string.IsNullOrWhiteSpace(answer) || answer.Length > 700))
                return BadRequest(new { message = "Answer every registration question using at most 700 characters." });
            if (questions.Length != 0 || policy?.RequiresApproval == true)
            {
                application ??= new RegistrationApplication { HackathonId = id, UserId = userId };
                if (db.Entry(application).State == EntityState.Detached) db.RegistrationApplications.Add(application);
                application.Answers = JsonSerializer.Serialize(questions.Zip(answers, (q, a) => new Answer(q, a.Trim())));
                application.Status = policy?.RequiresApproval == true ? "Pending" : "Approved";

                if (application.Status == "Pending")
                {
                    await db.SaveChangesAsync(cancellation);
                    await transaction.CommitAsync(cancellation);
                    return StatusCode(202, new { pending = true, message = "Your application is awaiting organizer review." });
                }
            }
            var options = await db.EventOptions.FindAsync([id], cancellation);
            var existingWaitlist = await db.EventWaitlist.FindAsync([id, userId], cancellation);
            if (options?.RegistrationCapacity is int capacity &&
                await db.Registrations.CountAsync(x => x.HackathonId == id, cancellation) >= capacity)
            {
                if (application is not null) application.Status = "Waitlisted";
                if (existingWaitlist is null)
                {
                    db.EventWaitlist.Add(new EventWaitlistEntry { HackathonId = id, UserId = userId, JoinedAt = DateTime.UtcNow });
                }
                await db.SaveChangesAsync(cancellation);
                await transaction.CommitAsync(cancellation);
                return StatusCode(202, new { waitlisted = true, message = "This event is full. You are on its waitlist." });
            }

            if (application is not null) application.Status = "Approved";
            if (existingWaitlist is not null) db.EventWaitlist.Remove(existingWaitlist);
            pass = new Registration
            {
                HackathonId = id,
                UserId = userId,
                Code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
                RegisteredAt = DateTime.UtcNow
            };
            db.Registrations.Add(pass);
            await db.SaveChangesAsync(cancellation);
            await transaction.CommitAsync(cancellation);
        }

        var recipient = await db.Users.Where(user => user.Id == userId)
            .Select(user => user.Email).SingleAsync(cancellation);
        using var deliveryTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var emailStatus = await SendPass(recipient, hackathon, pass.Code, deliveryTimeout.Token);
        return StatusCode(201, new { created = true, emailStatus });
    }

    public record PolicyInput([MaxLength(1000)] string? Questions, bool RequiresApproval);
    public record ApplicationDecision(bool Approve);

    [AllowAnonymous, HttpGet("hackathons/{id:int}/registration-form")]
    public async Task<IActionResult> Form(int id, CancellationToken cancellation)
    {
        if (!await db.Hackathons.AnyAsync(x => x.Id == id && x.IsPublished, cancellation)) return NotFound();
        var policy = await db.RegistrationPolicies.FindAsync([id], cancellation);
        return Ok(new { questions = policy?.QuestionList() ?? [], requiresApproval = policy?.RequiresApproval ?? false });
    }

    [HttpPut("hackathons/{id:int}/registration-form")]
    public async Task<IActionResult> SaveForm(int id, PolicyInput input, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        if (!await CanManageRegistration(id, cancellation)) return Forbid();
        var questions = (input.Questions ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (questions.Length > 5 || questions.Any(x => x.Length > 180))
            return BadRequest(new { message = "Enter up to five questions, each on its own line and at most 180 characters." });
        var policy = await db.RegistrationPolicies.FindAsync([id], cancellation);
        if (policy is null)
        {
            policy = new RegistrationPolicy { HackathonId = id };
            db.RegistrationPolicies.Add(policy);
        }
        policy.Questions = string.Join('\n', questions);
        policy.RequiresApproval = input.RequiresApproval;
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return NoContent();
    }

    [HttpGet("hackathons/{id:int}/applications")]
    public async Task<IActionResult> Applications(int id, [FromQuery] int after, CancellationToken cancellation)
    {
        if (!await CanManageRegistration(id, cancellation)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var items = await db.RegistrationApplications.Where(x => x.HackathonId == id && x.UserId > after)
            .OrderBy(x => x.UserId).Take(51)
            .Select(x => new { x.UserId, x.User.FullName, x.Status, x.Answers }).ToListAsync(cancellation);
        return Ok(new
        {
            rows = items.Take(50).Select(x => new { x.UserId, x.FullName, x.Status, answers = JsonSerializer.Deserialize<Answer[]>(x.Answers) }),
            next = items.Count > 50 ? (int?)items[49].UserId : null
        });
    }

    [HttpPut("hackathons/{id:int}/applications/{applicant:int}")]
    public async Task<IActionResult> Decide(int id, int applicant, ApplicationDecision input, CancellationToken cancellation)
    {
        string? code = null;
        Hackathon? hackathon;
        await using (var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation))
        {
            if (!await CanManageRegistration(id, cancellation)) return Forbid();
            var application = await db.RegistrationApplications.FindAsync([id, applicant], cancellation);
            if (application is null) return NotFound();
            if (application.Status != "Pending") return Conflict(new { message = "This application is no longer pending." });
            hackathon = await db.Hackathons.FindAsync([id], cancellation);
            if (input.Approve)
            {
                if (hackathon!.EndDate <= DateTime.UtcNow)
                    return Conflict(new { message = "This event has ended." });
                var options = await db.EventOptions.FindAsync([id], cancellation);
                if (options?.RegistrationCapacity is int capacity &&
                    await db.Registrations.CountAsync(x => x.HackathonId == id, cancellation) >= capacity)
                    return Conflict(new { message = "This event is full." });

                code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
                db.Registrations.Add(new Registration { HackathonId = id, UserId = applicant, Code = code, RegisteredAt = DateTime.UtcNow });
                var waitlist = await db.EventWaitlist.FindAsync([id, applicant], cancellation);
                if (waitlist is not null) db.EventWaitlist.Remove(waitlist);
            }
            application.Status = input.Approve ? "Approved" : "Declined";
            await db.SaveChangesAsync(cancellation);
            await transaction.CommitAsync(cancellation);
        }
        if (code is null) return Ok(new { status = "Declined" });

        var recipient = await db.Users.Where(x => x.Id == applicant).Select(x => x.Email).SingleAsync(cancellation);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var emailStatus = await SendPass(recipient, hackathon!, code, timeout.Token);
        return Ok(new { status = "Approved", emailStatus });
    }

    private Task<bool> CanManageRegistration(int id, CancellationToken cancellation)
    {
        var userId = UserId;
        var admin = User.IsInRole("Administrator");
        return db.Hackathons.AnyAsync(x => x.Id == id && x.IsPublished &&
            (admin || x.OrganizerId == userId || db.CoOrganizers.Any(co => co.HackathonId == id && co.UserId == userId)), cancellation);
    }
    [HttpGet("hackathons/{id:int}/pass/qr")]
    public async Task<IActionResult> Qr(int id, CancellationToken cancellation)
    {
        var pass = await db.Registrations.FindAsync([id, UserId], cancellation);
        if (pass is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return File(PassMail.Qr(pass.Code), "image/png");
    }

    [HttpPost("hackathons/{id:int}/pass/email")]
    [EnableRateLimiting("pass-mail")]
    public async Task<IActionResult> Email(int id, CancellationToken cancellation)
    {
        var pass = await db.Registrations.Include(x => x.Hackathon).Include(x => x.User)
            .SingleOrDefaultAsync(x => x.HackathonId == id && x.UserId == UserId, cancellation);
        if (pass is null) return NotFound();
        using var deliveryTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deliveryTimeout.CancelAfter(TimeSpan.FromSeconds(12));
        var status = await SendPass(pass.User.Email, pass.Hackathon, pass.Code, deliveryTimeout.Token);
        return status == "failed"
            ? StatusCode(503, new { message = "Email delivery failed. Your pass is still available in My passes." })
            : Ok(new { status });
    }

    private async Task<string> SendPass(string recipient, Hackathon hackathon, string code, CancellationToken cancellation)
    {
        try
        {
            return await mail.Send(recipient, hackathon, code, cancellation);
        }
        catch (Exception exception) when (exception is System.Net.Mail.SmtpException or IOException or
            UnauthorizedAccessException or InvalidOperationException or FormatException or OperationCanceledException or TimeZoneNotFoundException or InvalidTimeZoneException or HttpRequestException or System.Text.Json.JsonException)
        {
            logger.LogWarning("Pass email delivery failed for event {HackathonId} ({ErrorType}).", hackathon.Id, exception.GetType().Name);
            return "failed";
        }
    }

    private IQueryable<Hackathon> CheckInEvents()
    {
        var userId = UserId;
        var admin = User.IsInRole("Administrator");
        return db.Hackathons.Where(x => x.IsPublished && (admin || x.OrganizerId == userId || db.CoOrganizers.Any(co => co.HackathonId == x.Id && co.UserId == userId) ||
            db.CheckInVolunteers.Any(volunteer => volunteer.HackathonId == x.Id && volunteer.UserId == userId)));
    }

    [HttpGet("check-in/events")]
    public async Task<IActionResult> Events(CancellationToken cancellation)
    {
        var admin = User.IsInRole("Administrator");
        var rows = await CheckInEvents()
            .OrderBy(x => x.StartDate)
            .Select(x => new
            {
                x.Id, x.Title, canManage = admin || x.OrganizerId == UserId || db.CoOrganizers.Any(co => co.HackathonId == x.Id && co.UserId == UserId), canDelegate = admin || x.OrganizerId == UserId,
                registered = db.Registrations.Count(r => r.HackathonId == x.Id),
                checkedIn = db.Registrations.Count(r => r.HackathonId == x.Id && r.CheckedInAt != null)
            }).ToListAsync(cancellation);
        return Ok(rows);
    }

    public record CheckInInput([Required, StringLength(32, MinimumLength = 32)] string Code);

    [HttpPost("hackathons/{id:int}/check-in")]
    public async Task<IActionResult> CheckIn(int id, CheckInInput input, CancellationToken cancellation)
    {
        var hackathon = await db.Hackathons.FindAsync([id], cancellation);
        if (hackathon is null || !hackathon.IsPublished) return NotFound();
        if (!await CheckInEvents().AnyAsync(x => x.Id == id, cancellation)) return Forbid();

        var code = input.Code.ToUpperInvariant();
        var match = db.Registrations.Where(x => x.HackathonId == id && x.Code == code);
        var recorded = await match.Where(x => x.CheckedInAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.CheckedInAt, DateTime.UtcNow), cancellation);
        var attendee = await match.Select(x => new { name = x.User.FullName }).SingleOrDefaultAsync(cancellation);
        return attendee is null
            ? NotFound(new { message = "This pass does not belong to the selected hackathon." })
            : Ok(new { attendee.name, alreadyCheckedIn = recorded == 0 });
    }
}
