using Microsoft.AspNetCore.RateLimiting;

namespace AgendaClinic.Api;

/// <summary>
/// Serves the Blazor WebAssembly client (project AgendaClinic.Web) from the API's own origin: one deployment,
/// no CORS, and the SignalR hub on the same host.
/// </summary>
public static class WebClientHosting
{
    /// <summary>Paths that belong to the server and must never fall back to the client's <c>index.html</c>.</summary>
    private const string ClientRoutes = "{*path:regex(^(?!api/|hubs/|health/|openapi/|fhir/|swagger).*$):nonfile}";

    /// <summary>
    /// Maps the client's static assets and the SPA fallback, both anonymous (the client signs in by itself) and
    /// outside the rate limiter (a first visit downloads dozens of files). Without a static-assets manifest
    /// (e.g. integration tests) the root redirects to Swagger or the health check instead.
    /// </summary>
    public static WebApplication MapWebClient(this WebApplication app, bool rateLimiterEnabled)
    {
        var manifest = Path.Combine(AppContext.BaseDirectory, $"{app.Environment.ApplicationName}.staticwebassets.endpoints.json");
        if (!File.Exists(manifest))
        {
            var swagger = app.Configuration.GetValue("Api:EnableSwagger", false);
            app.MapGet("/", () => Results.Redirect(swagger ? "/swagger" : "/health/live")).AllowAnonymous().ExcludeFromDescription();
            return app;
        }

        var assets = app.MapStaticAssets().AllowAnonymous();
        // The regex constraint rejects an empty path, so the root gets its own fallback.
        var root = app.MapFallbackToFile("/", "index.html").AllowAnonymous();
        var fallback = app.MapFallbackToFile(ClientRoutes, "index.html").AllowAnonymous();
        if (rateLimiterEnabled)
        {
            assets.DisableRateLimiting();
            root.DisableRateLimiting();
            fallback.DisableRateLimiting();
        }

        return app;
    }
}
