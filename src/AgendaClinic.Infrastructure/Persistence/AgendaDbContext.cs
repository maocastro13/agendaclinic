using AgendaClinic.Application.Abstractions;
using AgendaClinic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AgendaClinic.Infrastructure.Persistence;

/// <summary>EF Core context over SQL Server; the single database shared by every clinic.</summary>
public sealed class AgendaDbContext(DbContextOptions<AgendaDbContext> options) : DbContext(options), IAgendaDbContext
{
    /// <inheritdoc />
    public DbSet<Clinic> Clinics => Set<Clinic>();
    /// <inheritdoc />
    public DbSet<ClinicTravelTime> ClinicTravelTimes => Set<ClinicTravelTime>();
    /// <inheritdoc />
    public DbSet<Doctor> Doctors => Set<Doctor>();
    /// <inheritdoc />
    public DbSet<DoctorClinicSchedule> DoctorClinicSchedules => Set<DoctorClinicSchedule>();
    /// <inheritdoc />
    public DbSet<Patient> Patients => Set<Patient>();
    /// <inheritdoc />
    public DbSet<Procedure> Procedures => Set<Procedure>();
    /// <inheritdoc />
    public DbSet<Appointment> Appointments => Set<Appointment>();
    /// <inheritdoc />
    public DbSet<AppointmentService> AppointmentServices => Set<AppointmentService>();
    /// <inheritdoc />
    public DbSet<ExternalBlock> ExternalBlocks => Set<ExternalBlock>();
    /// <inheritdoc />
    public DbSet<ExternalCalendarLink> ExternalCalendarLinks => Set<ExternalCalendarLink>();
    /// <inheritdoc />
    public DbSet<ReplicationTask> ReplicationTasks => Set<ReplicationTask>();
    /// <inheritdoc />
    public DbSet<UserAccount> Users => Set<UserAccount>();
    /// <inheritdoc />
    public DbSet<Reminder> Reminders => Set<Reminder>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AgendaDbContext).Assembly);
        SeedData.Apply(modelBuilder);
    }
}
