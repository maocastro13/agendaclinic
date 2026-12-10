using AgendaClinic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AgendaClinic.Application.Abstractions;

/// <summary>Persistence boundary used by the application services. Implemented by Infrastructure with EF Core + SQL Server.</summary>
public interface IAgendaDbContext
{
    /// <summary>Clinics.</summary>
    DbSet<Clinic> Clinics { get; }
    /// <summary>Travel times between clinics.</summary>
    DbSet<ClinicTravelTime> ClinicTravelTimes { get; }
    /// <summary>Doctors.</summary>
    DbSet<Doctor> Doctors { get; }
    /// <summary>Working hours per doctor and clinic.</summary>
    DbSet<DoctorClinicSchedule> DoctorClinicSchedules { get; }
    /// <summary>Patients.</summary>
    DbSet<Patient> Patients { get; }
    /// <summary>Procedures.</summary>
    DbSet<Procedure> Procedures { get; }
    /// <summary>Appointments.</summary>
    DbSet<Appointment> Appointments { get; }
    /// <summary>Additional services of appointments.</summary>
    DbSet<AppointmentService> AppointmentServices { get; }
    /// <summary>Blocks imported from external calendars.</summary>
    DbSet<ExternalBlock> ExternalBlocks { get; }
    /// <summary>Links between doctors and external clinics.</summary>
    DbSet<ExternalCalendarLink> ExternalCalendarLinks { get; }
    /// <summary>Manual replication queue.</summary>
    DbSet<ReplicationTask> ReplicationTasks { get; }
    /// <summary>Reminders sent to patients.</summary>
    DbSet<Reminder> Reminders { get; }
    /// <summary>Accounts that sign in to the web client.</summary>
    DbSet<UserAccount> Users { get; }

    /// <summary>Persists pending changes.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Serializes writes to one doctor's agenda. Acquiring the lock opens a database transaction on the
/// shared <see cref="IAgendaDbContext"/> and takes an exclusive application lock <c>doctor:{id}</c>
/// (SQL Server <c>sp_getapplock</c>), so "check availability + insert" is atomic across API instances.
/// </summary>
public interface IDoctorScheduleLock
{
    /// <summary>Begins the transaction and waits for the doctor's lock.</summary>
    /// <exception cref="ScheduleLockTimeoutException">When the lock is not granted in time.</exception>
    Task<IDoctorLockScope> AcquireAsync(int doctorId, CancellationToken cancellationToken = default);
}

/// <summary>Active doctor lock. Disposing without <see cref="CommitAsync"/> rolls the transaction back and releases the lock.</summary>
public interface IDoctorLockScope : IAsyncDisposable
{
    /// <summary>Commits the transaction, which releases the lock.</summary>
    Task CommitAsync(CancellationToken cancellationToken = default);
}

/// <summary>The doctor's agenda stayed locked by another booking for longer than the lock timeout.</summary>
public sealed class ScheduleLockTimeoutException : TimeoutException
{
    /// <summary>Creates the exception with a default message.</summary>
    public ScheduleLockTimeoutException()
        : base("The doctor's agenda is busy.")
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    public ScheduleLockTimeoutException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the underlying cause.</summary>
    public ScheduleLockTimeoutException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
