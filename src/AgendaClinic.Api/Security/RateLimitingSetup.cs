using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace AgendaClinic.Api.Security;

/// <summary>Settings of the per-client rate limiter (section <c>RateLimiting</c>).</summary>
public sealed class RateLimitingSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "RateLimiting";

    /// <summary>Turns the limiter on or off.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Requests allowed per client IP and window.</summary>
    public int PermitLimit { get; set; } = 300;

    /// <summary>Window length in seconds.</summary>
    public int WindowSeconds { get; set; } = 60;

    /// <summary>Sign-in attempts allowed per client IP and minute (brute-force protection on top of account lockout).</summary>
    public int LoginPermitLimit { get; set; } = 10;
}

/// <summary>Registers a fixed-window limiter partitioned by client IP that answers <c>429</c> with <c>Retry-After</c>.</summary>
public static class RateLimitingSetup
{
    /// <summary>Named policy of the sign-in endpoint.</summary>
    public const string LoginPolicy = "login";

    /// <summary>Adds the limiter services when enabled; returns whether the middleware must be used.</summary>
    public static bool AddAgendaRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(RateLimitingSettings.SectionName).Get<RateLimitingSettings>() ?? new RateLimitingSettings();
        if (!settings.Enabled)
        {
            return false;
        }

        var window = TimeSpan.FromSeconds(settings.WindowSeconds);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = settings.PermitLimit,
                        Window = window,
                        QueueLimit = 0,
                    }));
            options.AddPolicy(LoginPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = settings.LoginPermitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));
            options.OnRejected = (context, _) =>
            {
                var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var value) ? value : window;
                context.HttpContext.Response.Headers.RetryAfter =
                    ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
        });
        return true;
    }
}
