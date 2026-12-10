using AgendaClinic.Application.Abstractions;
using AgendaClinic.Infrastructure.Persistence;

namespace AgendaClinic.Api.Demo;

/// <summary>
/// Resets the public demo every night at <c>Demo:DailyResetHour</c> (clinic time), so visitors always find a clean
/// agenda with upcoming appointments. Only registered when that setting exists (environment Demo).
/// </summary>
public sealed partial class DemoResetWorker(
    IServiceScopeFactory scopes, IClinicClock clock, TimeProvider time, int resetHour, ILogger<DemoResetWorker> logger) : BackgroundService
{
    /// <summary>Time until the next reset at <paramref name="hour"/>:00 of the clinics' day.</summary>
    public static TimeSpan DelayUntilNext(DateTime clinicNow, int hour)
    {
        var next = clinicNow.Date.AddHours(hour);
        if (next <= clinicNow)
        {
            next = next.AddDays(1);
        }

        return next - clinicNow;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(DelayUntilNext(clock.Now, resetHour), time, stoppingToken);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().ResetAsync(stoppingToken);
                LogReset(logger);
            }
#pragma warning disable CA1031 // A failed reset must not stop the API; it is retried the next night.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                LogFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo data reset.")]
    private static partial void LogReset(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Demo data reset failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
