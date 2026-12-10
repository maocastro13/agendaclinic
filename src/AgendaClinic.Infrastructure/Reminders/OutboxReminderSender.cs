using AgendaClinic.Application.Abstractions;
using AgendaClinic.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace AgendaClinic.Infrastructure.Reminders;

/// <summary>
/// Demo sender: the stored <see cref="Reminder"/> row is the outbox shown in the web client, so nothing leaves the
/// system. A real deployment registers an e-mail or SMS implementation of <see cref="IReminderSender"/> instead.
/// </summary>
public sealed partial class OutboxReminderSender(ILogger<OutboxReminderSender> logger) : IReminderSender
{
    /// <inheritdoc />
    public Task SendAsync(Reminder reminder, CancellationToken cancellationToken = default)
    {
        LogQueued(logger, reminder.AppointmentId, reminder.Channel);
        return Task.CompletedTask;
    }

    // Patient data stays out of the logs: only the appointment id and the channel.
    [LoggerMessage(Level = LogLevel.Information, Message = "Reminder for appointment {AppointmentId} stored in the outbox ({Channel}).")]
    private static partial void LogQueued(ILogger logger, int appointmentId, Domain.Enums.ReminderChannel channel);
}
