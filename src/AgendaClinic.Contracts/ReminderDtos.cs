using System;

namespace AgendaClinic.Contracts
{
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
        /// <summary>Handed to the sender (in the demo: stored in the outbox).</summary>
        Sent = 0,
        /// <summary>The sender failed; the error is kept.</summary>
        Failed = 1,
    }

    /// <summary>A reminder in the outbox of the calling clinic.</summary>
    public class ReminderDto
    {
        /// <summary>Identifier.</summary>
        public int Id { get; set; }
        /// <summary>Appointment it reminds of.</summary>
        public int AppointmentId { get; set; }
        /// <summary>Start of the appointment when the reminder was sent.</summary>
        public DateTime AppointmentStart { get; set; }
        /// <summary>Patient's name.</summary>
        public string PatientName { get; set; } = string.Empty;
        /// <summary>Doctor's name.</summary>
        public string DoctorName { get; set; } = string.Empty;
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
    }
}
