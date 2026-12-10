using System.Globalization;
using AgendaClinic.Application.Abstractions;
using AgendaClinic.Contracts;
using AgendaClinic.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using DomainChannel = AgendaClinic.Domain.Enums.ReminderChannel;
using DomainReminderStatus = AgendaClinic.Domain.Enums.ReminderStatus;
using DomainStatus = AgendaClinic.Domain.Enums.AppointmentStatus;
using DomainType = AgendaClinic.Domain.Enums.AppointmentType;

namespace AgendaClinic.Application.Services;

/// <summary>
/// Sends the reminders that are due: booked appointments with <c>SendReminder</c> that start within the lead time and
/// have no reminder for their current start yet. Reading the agenda at send time (instead of scheduling a message when
/// booking) means moves and cancellations need no clean-up: a cancelled appointment is skipped and a moved one gets a
/// reminder for its new time.
/// </summary>
public sealed class ReminderDispatcher(IAgendaDbContext db, IReminderSender sender, IClinicClock clock)
{
    /// <summary>Default lead time.</summary>
    public static readonly TimeSpan DefaultLead = TimeSpan.FromHours(24);

    private const int BatchSize = 100;
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-CO");

    /// <summary>Sends every due reminder; returns how many were processed.</summary>
    public async Task<int> DispatchDueAsync(TimeSpan lead, CancellationToken ct = default)
    {
        var now = clock.Now;
        var until = now + lead;
        var due = await db.Appointments.AsNoTracking()
            .Where(a => a.Status == DomainStatus.Booked && a.SendReminder && a.Start > now && a.Start <= until
                && !db.Reminders.Any(r => r.AppointmentId == a.Id && r.AppointmentStart == a.Start))
            .OrderBy(a => a.Start)
            .Select(a => new DueAppointment(a.Id, a.Start, a.Type, a.Patient!.FullName, a.Patient.Phone, a.Patient.Email,
                a.Doctor!.FullName, a.Procedure!.Name, a.Clinic!.Name, a.Clinic.Address))
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var appointment in due)
        {
            var reminder = Compose(appointment, now);
            try
            {
                await sender.SendAsync(reminder, ct);
                reminder.Status = DomainReminderStatus.Sent;
            }
#pragma warning disable CA1031 // A failed delivery is recorded on the reminder; it must not stop the batch.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                reminder.Status = DomainReminderStatus.Failed;
                reminder.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            }

            db.Reminders.Add(reminder);
            await db.SaveChangesAsync(ct);
        }

        return due.Count;
    }

    /// <summary>Latest reminders of the appointments of a clinic, newest first.</summary>
    public async Task<List<ReminderDto>> GetOutboxAsync(int clinicId, int take = 100, CancellationToken ct = default)
    {
        var rows = await db.Reminders.AsNoTracking()
            .Where(r => r.Appointment!.ClinicId == clinicId)
            .OrderByDescending(r => r.ProcessedAt).ThenByDescending(r => r.Id)
            .Take(Math.Clamp(take, 1, 500))
            .Select(r => new
            {
                r.Id, r.AppointmentId, r.AppointmentStart, PatientName = r.Appointment!.Patient!.FullName, DoctorName = r.Appointment.Doctor!.FullName,
                r.Channel, r.Recipient, r.Body, r.ProcessedAt, r.Status, r.Error,
            })
            .ToListAsync(ct);

        // Enums are stored as strings; they are mapped to the contract after reading.
        return rows.Select(r => new ReminderDto
        {
            Id = r.Id,
            AppointmentId = r.AppointmentId,
            AppointmentStart = r.AppointmentStart,
            PatientName = r.PatientName,
            DoctorName = r.DoctorName,
            Channel = (ReminderChannel)r.Channel,
            Recipient = r.Recipient,
            Body = r.Body,
            ProcessedAt = r.ProcessedAt,
            Status = (ReminderStatus)r.Status,
            Error = r.Error,
        }).ToList();
    }

    private static Reminder Compose(DueAppointment a, DateTime now)
    {
        var hasEmail = !string.IsNullOrWhiteSpace(a.PatientEmail);
        var firstName = a.PatientName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? a.PatientName;
        var when = a.Start.ToString("dddd d 'de' MMMM 'a las' HH:mm", Spanish);
        var where = a.Type == DomainType.Virtual
            ? "Es una cita virtual: el enlace le llegará por este medio."
            : $"Lugar: {a.ClinicName}, {a.ClinicAddress}.";

        return new Reminder
        {
            AppointmentId = a.Id,
            AppointmentStart = a.Start,
            Channel = hasEmail ? DomainChannel.Email : DomainChannel.Sms,
            Recipient = hasEmail ? a.PatientEmail! : a.PatientPhone,
            Body = $"Hola {firstName}, le recordamos su cita de {a.ProcedureName} con {a.DoctorName} el {when}. {where} "
                + "Si necesita cambiarla, comuníquese con la sede.",
            ProcessedAt = now,
        };
    }

    private sealed record DueAppointment(
        int Id, DateTime Start, DomainType Type, string PatientName, string PatientPhone, string? PatientEmail,
        string DoctorName, string ProcedureName, string ClinicName, string ClinicAddress);
}
