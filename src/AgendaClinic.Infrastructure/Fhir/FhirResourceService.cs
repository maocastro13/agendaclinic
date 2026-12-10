using AgendaClinic.Application.Abstractions;
using Hl7.Fhir.Model;
using Microsoft.EntityFrameworkCore;

namespace AgendaClinic.Infrastructure.Fhir;

/// <summary>
/// Reads FHIR resources scoped to the caller's clinic: patients and appointments of other clinics are reported as not
/// found, exactly like the JSON API. Practitioners are shared by every clinic.
/// </summary>
public sealed class FhirResourceService(IAgendaDbContext db, IClinicClock clock)
{
    /// <summary>Largest page returned by an Appointment search.</summary>
    public const int MaxSearchResults = 200;

    /// <summary>A patient registered by <paramref name="clinicId"/>, or null.</summary>
    public async Task<Patient?> GetPatientAsync(int clinicId, int id, CancellationToken ct = default)
    {
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id && p.ClinicId == clinicId, ct);
        if (patient is null)
        {
            return null;
        }

        var clinicName = await db.Clinics.Where(c => c.Id == clinicId).Select(c => c.Name).FirstAsync(ct);
        return FhirMapper.ToPatient(patient, clinicName);
    }

    /// <summary>A doctor, or null.</summary>
    public async Task<Practitioner?> GetPractitionerAsync(int id, CancellationToken ct = default)
    {
        var doctor = await db.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
        return doctor is null ? null : FhirMapper.ToPractitioner(doctor);
    }

    /// <summary>An appointment booked by <paramref name="clinicId"/>, or null.</summary>
    public async Task<Appointment?> GetAppointmentAsync(int clinicId, int id, CancellationToken ct = default)
    {
        var appointment = await Appointments().FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId, ct);
        return appointment is null ? null : FhirMapper.ToAppointment(appointment, clock.TimeZone);
    }

    /// <summary>Appointments of <paramref name="clinicId"/>, optionally on one day and for one doctor, ordered by start.</summary>
    public async Task<List<Appointment>> SearchAppointmentsAsync(int clinicId, DateTime? date, int? practitionerId, CancellationToken ct = default)
    {
        var query = Appointments().Where(a => a.ClinicId == clinicId);
        if (date is { } day)
        {
            var from = day.Date;
            var to = from.AddDays(1);
            query = query.Where(a => a.Start >= from && a.Start < to);
        }

        if (practitionerId is { } doctorId)
        {
            query = query.Where(a => a.DoctorId == doctorId);
        }

        var appointments = await query.OrderBy(a => a.Start).ThenBy(a => a.Id).Take(MaxSearchResults).ToListAsync(ct);
        return appointments.Select(a => FhirMapper.ToAppointment(a, clock.TimeZone)).ToList();
    }

    /// <summary>The server's CapabilityStatement.</summary>
    public CapabilityStatement Capabilities() =>
        FhirMapper.Capabilities(new DateTimeOffset(clock.Now, clock.TimeZone.GetUtcOffset(clock.Now)));

    private IQueryable<Domain.Entities.Appointment> Appointments() =>
        db.Appointments.AsNoTracking().Include(a => a.Patient).Include(a => a.Doctor).Include(a => a.Procedure).Include(a => a.Clinic);
}
