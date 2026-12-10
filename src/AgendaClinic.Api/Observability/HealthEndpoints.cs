using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AgendaClinic.Api.Observability;

/// <summary>Liveness and readiness endpoints for container orchestrators and App Service health checks.</summary>
public static class HealthEndpoints
{
    /// <summary>Liveness: the process answers. No dependency is checked.</summary>
    public const string LivePath = "/health/live";

    /// <summary>Readiness: the database answers.</summary>
    public const string ReadyPath = "/health/ready";

    /// <summary>Tag of the checks that take part in readiness.</summary>
    public const string ReadyTag = "ready";

    /// <summary>Maps <see cref="LivePath"/> and <see cref="ReadyPath"/>, both anonymous.</summary>
    public static IEndpointRouteBuilder MapAgendaHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks(LivePath, new HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = WriteJsonAsync,
        }).AllowAnonymous();

        endpoints.MapHealthChecks(ReadyPath, new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(ReadyTag),
            ResponseWriter = WriteJsonAsync,
        }).AllowAnonymous();

        return endpoints;
    }

    private static Task WriteJsonAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var body = new
        {
            status = report.Status.ToString(),
            durationMs = (int)report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.ToDictionary(
                e => e.Key,
                e => new { status = e.Value.Status.ToString(), durationMs = (int)e.Value.Duration.TotalMilliseconds }),
        };
        return JsonSerializer.SerializeAsync(context.Response.Body, body, JsonSerializerOptions.Web, context.RequestAborted);
    }
}
