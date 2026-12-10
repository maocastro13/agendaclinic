using AgendaClinic.Domain.Entities;

namespace AgendaClinic.Application.Abstractions;

/// <summary>Delivers a reminder (e-mail or SMS). The demo uses an outbox that only records it.</summary>
public interface IReminderSender
{
    /// <summary>Sends the reminder; throws when delivery fails.</summary>
    Task SendAsync(Reminder reminder, CancellationToken cancellationToken = default);
}
