using System.Diagnostics;
using Serilog.Context;

namespace AgendaClinic.Api.Observability;

/// <summary>
/// Gives every request a correlation id: the caller's <c>X-Correlation-ID</c> when it is safe to echo,
/// otherwise the W3C trace id. The id is returned in the response header and attached to every log event.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    /// <summary>Header that carries the correlation id.</summary>
    public const string HeaderName = "X-Correlation-ID";

    /// <summary>Key of the correlation id in <see cref="HttpContext.Items"/>.</summary>
    public const string ItemKey = "CorrelationId";

    private const int MaxLength = 64;

    /// <summary>Handles the request.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = IsSafe(context.Request.Headers[HeaderName].ToString())
            ? context.Request.Headers[HeaderName].ToString()
            : Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

        context.Items[ItemKey] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(ItemKey, correlationId))
        {
            await next(context);
        }
    }

    /// <summary>Accepts only short ids made of letters, digits, '-', '_' and '.', so logs and headers cannot be forged.</summary>
    internal static bool IsSafe(string value) =>
        value.Length is > 0 and <= MaxLength
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
