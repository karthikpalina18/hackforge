using HackForge.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;

[ApiController]
public class OperationsController(HackForgeDbContext db) : ControllerBase
{
    [HttpGet("/health/live")]
    public IActionResult Live() => Ok(new { status = "healthy" });

    [HttpGet("/health/ready")]
    public async Task<IActionResult> Ready(CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            if (await db.Database.CanConnectAsync(timeout.Token))
                return Ok(new { status = "ready" });
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return StatusCode(503, new { status = "unavailable" });
        }
        return StatusCode(503, new { status = "unavailable" });
    }

    [Authorize(Roles = "Administrator")]
    [HttpGet("/api/admin/audit")]
    public async Task<IActionResult> Audit([FromQuery] long? before, CancellationToken cancellation)
    {
        Response.Headers.CacheControl = "no-store";
        var query = db.AuditEntries.AsNoTracking();
        if (before is long cursor) query = query.Where(x => x.Id < cursor);
        var entries = await query.OrderByDescending(x => x.Id).Take(51).ToListAsync(cancellation);
        return Ok(new { entries = entries.Take(50), next = entries.Count > 50 ? (long?)entries[49].Id : null });
    }
    [Authorize(Roles = "Administrator")]
    [HttpGet("/api/admin/accounts")]
    public async Task<IActionResult> Accounts([FromQuery] int after, CancellationToken cancellation)
    {
        Response.Headers.CacheControl = "no-store";
        var accounts = await db.Users.AsNoTracking().Where(user => user.Id > after).OrderBy(user => user.Id)
            .Take(51).Select(user => new { user.Id, user.FullName, user.Email, user.Role }).ToListAsync(cancellation);
        return Ok(new { rows = accounts.Take(50), next = accounts.Count > 50 ? (int?)accounts[49].Id : null });
    }

    public record RoleInput(string Role);

    [Authorize(Roles = "Administrator")]
    [HttpPut("/api/admin/accounts/{id:int}/role")]
    public async Task<IActionResult> SetRole(int id, RoleInput input, CancellationToken cancellation)
    {
        if (input.Role is not ("Participant" or "Organizer" or "Judge"))
            return BadRequest(new { message = "Choose Participant, Organizer, or Judge." });

        var updated = await db.Users.Where(account => account.Id == id && account.Role != "Administrator" && account.Role != input.Role)
            .ExecuteUpdateAsync(update => update.SetProperty(account => account.Role, input.Role)
                .SetProperty(account => account.SessionVersion, account => account.SessionVersion + 1), cancellation);
        if (updated == 1) return NoContent();
        var role = await db.Users.Where(account => account.Id == id).Select(account => account.Role).SingleOrDefaultAsync(cancellation);
        if (role == input.Role) return NoContent();
        return role is null ? NotFound() : Conflict(new { message = "Administrator roles cannot be changed here." });
    }

}
