using AgendaClinic.Application.Services;

namespace AgendaClinic.Api.Reminders;

/// <summary>Settings of the reminder worker (section <c>Reminders</c>).</summary>
public sealed class ReminderSettings
{
    /// <summary>Configuration section.</summary>
    public const string Section = "Reminders";

    /// <summary>Runs the worker. Off in integration tests, which call the dispatcher directly.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Seconds between two passes.</summary>
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>How long before the appointment the reminder goes out.</summary>
    public int LeadHours { get; set; } = 24;
}

/// <summary>Background service that sends the due reminders on a fixed interval.</summary>
public sealed partial class ReminderWorker(IServiceScopeFactory scopes, ReminderSettings settings, TimeProvider time, ILogger<ReminderWorker> logger)
    : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, settings.IntervalSeconds)), time);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var sent = await scope.ServiceProvider.GetRequiredService<ReminderDispatcher>()
                    .DispatchDueAsync(TimeSpan.FromHours(settings.LeadHours), stoppingToken);
                if (sent > 0)
                {
                    LogSent(logger, sent);
                }
            }
#pragma warning disable CA1031 // The worker must survive a failed pass (e.g. the database is waking up).
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                LogFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Processed {Count} reminder(s).")]
    private static partial void LogSent(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reminder pass failed; retrying on the next tick.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
