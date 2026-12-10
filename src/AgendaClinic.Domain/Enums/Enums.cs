namespace AgendaClinic.Domain.Enums;

/// <summary>Whether the appointment is attended in person or remotely.</summary>
public enum AppointmentType
{
    /// <summary>Patient attends the clinic.</summary>
    InPerson = 0,
    /// <summary>Video consultation.</summary>
    Virtual = 1,
}

/// <summary>Lifecycle of an appointment (aligned with FHIR Appointment.status).</summary>
public enum AppointmentStatus
{
    /// <summary>Confirmed booking; it occupies the doctor's agenda.</summary>
    Booked = 0,
    /// <summary>Cancelled; it no longer occupies the agenda.</summary>
    Cancelled = 1,
    /// <summary>The patient attended.</summary>
    Fulfilled = 2,
}

/// <summary>How the agenda of an external clinic is kept in sync.</summary>
public enum ExternalSyncMode
{
    /// <summary>The external clinic publishes or consumes an iCalendar feed.</summary>
    Ics = 0,
    /// <summary>The external clinic has no integration; a receptionist replicates changes by hand.</summary>
    Manual = 1,
}

/// <summary>Change that must be replicated in an external system.</summary>
public enum ReplicationAction
{
    /// <summary>A new appointment was booked.</summary>
    Create = 0,
    /// <summary>An appointment was moved.</summary>
    Move = 1,
    /// <summary>An appointment was cancelled.</summary>
    Cancel = 2,
}

/// <summary>Reason why a candidate appointment cannot be booked.</summary>
public enum ViolationCode
{
    /// <summary>The start is in the past.</summary>
    PastDate,
    /// <summary>The end is not after the start.</summary>
    InvalidRange,
    /// <summary>Outside the doctor's working hours at that clinic.</summary>
    OutsideWorkingHours,
    /// <summary>Overlaps another appointment of the same doctor (including buffers).</summary>
    Overlap,
    /// <summary>Not enough travel time to or from an appointment at another clinic.</summary>
    TravelTime,
    /// <summary>Overlaps a block imported from an external calendar.</summary>
    ExternalBlock,
}

/// <summary>Channel a reminder is sent through.</summary>
public enum ReminderChannel
{
    /// <summary>E-mail, when the patient has an address.</summary>
    Email = 0,
    /// <summary>Text message to the patient's phone.</summary>
    Sms = 1,
}

/// <summary>Delivery state of a reminder.</summary>
public enum ReminderStatus
{
    /// <summary>Handed to the sender.</summary>
    Sent = 0,
    /// <summary>The sender failed.</summary>
    Failed = 1,
}
