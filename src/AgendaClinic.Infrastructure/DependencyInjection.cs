using AgendaClinic.Application.Abstractions;
using AgendaClinic.Infrastructure.Calendar;
using AgendaClinic.Infrastructure.Fhir;
using AgendaClinic.Infrastructure.Persistence;
using AgendaClinic.Infrastructure.Reminders;
using AgendaClinic.Infrastructure.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AgendaClinic.Infrastructure;

/// <summary>Service registration for the Infrastructure layer.</summary>
public static class DependencyInjection
{
    /// <summary>Registers the EF Core context, the doctor schedule lock and the demo data seeder.</summary>
    /// <exception cref="InvalidOperationException">When the <c>ConnectionStrings:AgendaClinic</c> setting is missing.</exception>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("AgendaClinic")
            ?? throw new InvalidOperationException(
                "Missing connection string 'ConnectionStrings:AgendaClinic'. Configure it in appsettings.json, user secrets or environment variables.");

        // No retry-on-failure: the execution strategy is incompatible with the user transactions used by SqlDoctorScheduleLock.
        services.AddDbContext<AgendaDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IAgendaDbContext>(sp => sp.GetRequiredService<AgendaDbContext>());
        services.AddScoped<IDoctorScheduleLock, SqlDoctorScheduleLock>();
        services.AddScoped<DemoDataSeeder>();
        services.AddScoped<DemoUserSeeder>();
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.TryAddScoped<IReminderSender, OutboxReminderSender>();
        services.AddScoped<FhirResourceService>();
        services.AddSingleton<ICalendarCodec>(sp => new IcalNetCalendarCodec(sp.GetRequiredService<IClinicClock>().TimeZone));
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    private const int StartupAttempts = 8;

    /// <summary>
    /// SQL errors raised while an Azure SQL database is paused, resuming or briefly unavailable
    /// (40613 database unavailable, 40197/40501 service busy, 49918–49920 not enough resources, -2 timeout).
    /// </summary>
    private static bool IsWakingUp(SqlException ex) => ex.Number is 40613 or 40197 or 40501 or 49918 or 49919 or 49920 or -2;

    /// <summary>Applies pending migrations and, optionally, inserts the demo accounts and the demo appointments.</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, bool seedDemoData, bool seedDemoUsers, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgendaDbContext>();
        var connectionString = db.Database.GetConnectionString();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.Database.MigrateAsync(ct);
                break;
            }
            catch (SqlException ex) when (LocalDbRecovery.CanRecover(ex, connectionString))
            {
                await LocalDbRecovery.AttachExistingFilesAsync(connectionString!, ct);
                await db.Database.MigrateAsync(ct);
                break;
            }
            catch (SqlException ex) when (attempt < StartupAttempts && IsWakingUp(ex))
            {
                // Azure SQL serverless resumes on the first connection, which takes about a minute.
                await Task.Delay(TimeSpan.FromSeconds(15), ct);
            }
        }

        if (seedDemoUsers)
        {
            await scope.ServiceProvider.GetRequiredService<DemoUserSeeder>().SeedAsync(ct);
        }

        if (seedDemoData)
        {
            await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync(ct);
        }
    }
}
