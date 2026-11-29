using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;

namespace HackForge.Services;

public class OperationsMiddleware(RequestDelegate next, ILogger<OperationsMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, IServiceScopeFactory scopes)
    {
        await next(context);

        var endpoint = context.GetEndpoint();
        if (endpoint is not RouteEndpoint route ||
            route.Metadata.GetMetadata<ControllerActionDescriptor>() is not { } action ||
            context.Response.StatusCode is < 200 or >= 300 ||
            !int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ||
            context.Request.Method is not ("POST" or "PUT" or "PATCH" or "DELETE"))
            return;

        var operation = action.ControllerName + "." + action.ActionName;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HackForgeDbContext>();
            db.AuditEntries.Add(new AuditEntry
            {
                ActorId = actorId,
                Action = operation,
                Route = route.RoutePattern.RawText ?? "",
                StatusCode = context.Response.StatusCode
            });
            await db.SaveChangesAsync(timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogError("Audit write failed for {Operation} by account {ActorId} ({FailureType}).",
                operation, actorId, exception.GetType().Name);
        }
    }
}
