using AgendaClinic.Application.Abstractions;
using AgendaClinic.Application.Common;
using AgendaClinic.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AgendaClinic.Application;

/// <summary>Registers the application services.</summary>
public static class DependencyInjection
{
    /// <summary>Adds the use-case services, the clinic clock and a no-op notifier (replaced by SignalR in the API).</summary>
    /// <param name="services">Service collection.</param>
    /// <param name="timeZoneId">Clinics' time zone (IANA id).</param>
    public static IServiceCollection AddApplication(this IServiceCollection services, string timeZoneId = ClinicClock.DefaultTimeZoneId)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IClinicClock>(sp => new ClinicClock(sp.GetRequiredService<TimeProvider>(), TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)));
        services.TryAddScoped<IAgendaNotifier, NullAgendaNotifier>();
        services.AddScoped<AgendaLoader>();
        services.AddScoped<CatalogService>();
        services.AddScoped<AgendaQueryService>();
        services.AddScoped<BookingService>();
        services.AddScoped<FederationService>();
        services.AddScoped<AuthService>();
        services.AddScoped<MetricsQueryService>();
        services.AddScoped<ReminderDispatcher>();
        return services;
    }
}
