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
}
