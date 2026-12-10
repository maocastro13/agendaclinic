using AgendaClinic.Application.Abstractions;
using AgendaClinic.Contracts;
using Microsoft.EntityFrameworkCore;
using DomainStatus = AgendaClinic.Domain.Enums.AppointmentStatus;
using DomainType = AgendaClinic.Domain.Enums.AppointmentType;

namespace AgendaClinic.Application.Services;

/// <summary>
/// Operational metrics for the dashboard: occupancy (booked minutes ÷ the doctors' scheduled minutes), appointments
/// per day, cancellation rate, virtual share and the most booked procedures.
/// </summary>
public sealed class MetricsQueryService(IAgendaDbContext db)
{
    /// <summary>Longest range accepted, in days.</summary>
    public const int MaxRangeDays = 92;

    /// <summary>Computes the metrics of <paramref name="clinicId"/> (null = every clinic) between two days, both inclusive.</summary>
    public async Task<MetricsDto> GetAsync(DateTime from, DateTime to, int? clinicId, CancellationToken ct = default)
    {
        from = from.Date;
        to = to.Date;
        var end = to.AddDays(1);

        var appointments = await db.Appointments.AsNoTracking()
            .Where(a => a.Start >= from && a.Start < end && (clinicId == null || a.ClinicId == clinicId))
            .Select(a => new { a.DoctorId, a.ClinicId, a.Start, a.End, a.BufferAfterMinutes, a.Status, a.Type, ProcedureName = a.Procedure!.Name })
            .ToListAsync(ct);
        var schedules = await db.DoctorClinicSchedules.AsNoTracking()
            .Where(s => clinicId == null || s.ClinicId == clinicId)
            .ToListAsync(ct);
        var doctors = await db.Doctors.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.FullName, ct);
        var clinics = await db.Clinics.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var active = appointments.Where(a => a.Status != DomainStatus.Cancelled).ToList();
        var days = Enumerable.Range(0, (end - from).Days).Select(i => from.AddDays(i)).ToList();

        var scheduled = schedules
            .GroupBy(s => (s.DoctorId, s.ClinicId))
            .ToDictionary(g => g.Key, g => days.Sum(day => g.Where(s => s.DayOfWeek == day.DayOfWeek).Sum(s => (int)(s.End - s.Start).TotalMinutes)));
        var booked = active
            .GroupBy(a => (a.DoctorId, a.ClinicId))
            .ToDictionary(g => g.Key, g => g.Sum(a => (int)(a.End - a.Start).TotalMinutes + a.BufferAfterMinutes));

        var occupancy = scheduled.Keys.Union(booked.Keys)
            .Select(key => new OccupancyDto
            {
                DoctorId = key.DoctorId,
                DoctorName = doctors.GetValueOrDefault(key.DoctorId, string.Empty),
                ClinicId = key.ClinicId,
                ClinicName = clinics.GetValueOrDefault(key.ClinicId, string.Empty),
                ScheduledMinutes = scheduled.GetValueOrDefault(key),
                BookedMinutes = booked.GetValueOrDefault(key),
                Occupancy = Ratio(booked.GetValueOrDefault(key), scheduled.GetValueOrDefault(key)),
            })
            .Where(o => o.ScheduledMinutes > 0 || o.BookedMinutes > 0)
            .OrderByDescending(o => o.Occupancy).ThenBy(o => o.DoctorName).ThenBy(o => o.ClinicName)
            .ToList();

        var perDay = active.GroupBy(a => a.Start.Date).ToDictionary(g => g.Key, g => g.Count());

        return new MetricsDto
        {
            From = from,
            To = to,
            ClinicId = clinicId,
            Appointments = active.Count,
            Cancelled = appointments.Count - active.Count,
            CancellationRate = Ratio(appointments.Count - active.Count, appointments.Count),
            VirtualShare = Ratio(active.Count(a => a.Type == DomainType.Virtual), active.Count),
            Occupancy = Ratio(occupancy.Sum(o => o.BookedMinutes), occupancy.Sum(o => o.ScheduledMinutes)),
            OccupancyByDoctor = occupancy,
            AppointmentsPerDay = days.Select(day => new DailyCountDto { Date = day, Count = perDay.GetValueOrDefault(day) }).ToList(),
            TopProcedures = active.GroupBy(a => a.ProcedureName)
                .Select(g => new NamedCountDto { Name = g.Key, Count = g.Count() })
                .OrderByDescending(p => p.Count).ThenBy(p => p.Name)
                .Take(5)
                .ToList(),
        };
    }

    private static double Ratio(int part, int whole) => whole == 0 ? 0 : Math.Round((double)part / whole, 4);
}
