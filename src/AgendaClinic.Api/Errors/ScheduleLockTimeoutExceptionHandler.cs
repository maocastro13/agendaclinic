using System.Globalization;
using AgendaClinic.Application.Abstractions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Errors;

/// <summary>
/// Turns <see cref="ScheduleLockTimeoutException"/> into <c>503 Service Unavailable</c> with <c>Retry-After</c>:
/// the request was valid, the doctor's agenda was just busy with another booking.
/// </summary>
public sealed partial class ScheduleLockTimeoutExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<ScheduleLockTimeoutExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>Seconds the client is asked to wait before retrying.</summary>
    public const int RetryAfterSeconds = 2;

    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not ScheduleLockTimeoutException)
        {
            return false;
        }

        LogLockTimeout(logger, exception);
        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        httpContext.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "La agenda del médico está ocupada.",
                Detail = "Otra sede está reservando con este médico en este momento. Intente de nuevo en unos segundos.",
            },
        });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Doctor schedule lock timed out")]
    private static partial void LogLockTimeout(ILogger logger, Exception exception);
}
