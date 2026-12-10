using AgendaClinic.Application.Abstractions;
using AgendaClinic.Domain.Entities;
using AgendaClinic.Domain.Enums;
using AgendaClinic.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace AgendaClinic.Infrastructure.Persistence;

/// <summary>
/// Creates demo appointments (relative to today) so the clients show data on first run, and resets the public demo.
/// "Today" is the clinics' day (<see cref="IClinicClock"/>), not the server's: a container runs in UTC.
/// </summary>
public sealed class DemoDataSeeder(AgendaDbContext db, IClinicClock clock)
{
    private sealed record Plan(int DayOffset, int Hour, int Minute, int DoctorId, int ClinicId, int PatientId, int ProcedureId, string[] Services);

    // Day offsets are working days counted from tomorrow (1 = first working day after today).
    private static readonly Plan[] Plans =
    [
        new(1, 8, 0, 1, 1, 1, 1, []),
        new(1, 9, 0, 1, 1, 2, 4, ["Anestesia local", "Registro fotográfico", "Kit posoperatorio"]),
        new(1, 14, 0, 1, 2, 4, 6, ["Registro fotográfico"]),
        new(1, 8, 30, 2, 1, 3, 3, ["Registro fotográfico"]),
        new(1, 8, 0, 3, 2, 5, 2, []),
        new(2, 9, 30, 4, 3, 7, 1, []),
        new(2, 10, 0, 2, 3, 8, 2, ["Anestesia local"]),
        new(2, 13, 0, 3, 2, 6, 3, ["Registro fotográfico"]),
        new(3, 9, 0, 4, 3, 9, 5, ["Anestesia local", "Kit posoperatorio"]),
        new(3, 8, 0, 1, 2, 4, 1, []),
        new(4, 10, 0, 2, 1, 1, 6, []),
        new(5, 9, 0, 3, 2, 5, 1, ["Registro fotográfico"]),
        new(5, 14, 30, 4, 3, 8, 6, []),
    ];

    /// <summary>Inserts the demo appointments when there is no upcoming one, so a demo never opens empty. Valid and deterministic.</summary>
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.Now;
        var tomorrow = now.Date.AddDays(1);
        if (await db.Appointments.AnyAsync(a => a.Start >= tomorrow && a.Status == AppointmentStatus.Booked, cancellationToken))
        {
            return;
        }

        var procedures = await db.Procedures.AsNoTracking().ToDictionaryAsync(p => p.Id, cancellationToken);
        var schedules = await db.DoctorClinicSchedules.AsNoTracking().ToListAsync(cancellationToken);
        var travelTimes = await db.ClinicTravelTimes.AsNoTracking().ToListAsync(cancellationToken);
        var blocks = await db.ExternalBlocks.AsNoTracking().ToListAsync(cancellationToken);
        var added = new List<Appointment>();

        foreach (var plan in Plans)
        {
            if (!procedures.TryGetValue(plan.ProcedureId, out var procedure))
            {
                continue;
            }

            // Starting at the planned day, move forward day by day until the doctor works at that clinic and the slot is valid.
            DateTime? found = null;
            for (var shift = 0; shift < 7 && found is null; shift++)
            {
                var attempt = NthWorkingDay(now.Date, plan.DayOffset).AddDays(shift).AddHours(plan.Hour).AddMinutes(plan.Minute);
                var candidate = new AppointmentCandidate(plan.DoctorId, plan.ClinicId, attempt, procedure);
                var agenda = new DoctorAgenda(plan.DoctorId, schedules, added, blocks, travelTimes);
                if (SchedulingPolicy.Validate(candidate, agenda, now).Count == 0)
                {
                    found = attempt;
                }
            }

            if (found is not { } start)
            {
                continue;
            }

            added.Add(new Appointment
            {
                DoctorId = plan.DoctorId,
                ClinicId = plan.ClinicId,
                PatientId = plan.PatientId,
                ProcedureId = plan.ProcedureId,
                Start = start,
                End = start + procedure.Duration,
                BufferAfterMinutes = procedure.BufferAfterMinutes,
                Type = AppointmentType.InPerson,
                SendReminder = true,
                Status = AppointmentStatus.Booked,
                Services = plan.Services.Select(s => new AppointmentService { Name = s }).ToList(),
            });
        }

        db.Appointments.AddRange(added);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Puts the demo back to its initial state: removes every appointment (with its services, reminders and replication
    /// tasks), imported calendar blocks and patients added by visitors, unlocks the demo accounts and seeds again.
    /// The catalog (clinics, doctors, schedules, procedures, seeded patients) is untouched.
    /// </summary>
    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.Appointments.ExecuteDeleteAsync(cancellationToken);
            await db.ExternalBlocks.ExecuteDeleteAsync(cancellationToken);
            await db.Patients.Where(p => p.Id > SeedData.LastSeededPatientId).ExecuteDeleteAsync(cancellationToken);
            await db.Users.ExecuteUpdateAsync(u => u.SetProperty(x => x.FailedSignInCount, 0).SetProperty(x => x.LockoutEndUtc, (DateTime?)null), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await SeedAsync(cancellationToken);
    }

    private static DateTime NthWorkingDay(DateTime today, int n)
    {
        var day = today;
        while (n > 0)
        {
            day = day.AddDays(1);
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                n--;
            }
        }

        return day;
    }
}
