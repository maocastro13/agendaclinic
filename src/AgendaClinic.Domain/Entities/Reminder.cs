using AgendaClinic.Domain.Enums;

namespace AgendaClinic.Domain.Entities;

/// <summary>
/// A reminder sent to the patient before an appointment. There is at most one per appointment and start time,
/// so moving an appointment produces a new reminder for the new time and a cancelled one never gets any.
/// </summary>
public class Reminder
{
    /// <summary>Identifier.</summary>
    public int Id { get; set; }
    /// <summary>Appointment it reminds of.</summary>
    public int AppointmentId { get; set; }
    /// <summary>Start of the appointment the reminder announced.</summary>
    public DateTime AppointmentStart { get; set; }
    /// <summary>Channel.</summary>
    public ReminderChannel Channel { get; set; }
    /// <summary>E-mail address or phone number.</summary>
    public string Recipient { get; set; } = string.Empty;
    /// <summary>Message text.</summary>
    public string Body { get; set; } = string.Empty;
    /// <summary>When it was processed (clinic time).</summary>
    public DateTime ProcessedAt { get; set; }
    /// <summary>Delivery state.</summary>
    public ReminderStatus Status { get; set; }
    /// <summary>Error of a failed delivery.</summary>
    public string? Error { get; set; }

    /// <summary>Navigation: appointment.</summary>
    public Appointment? Appointment { get; set; }
}
