using System.Globalization;
using System.Text.Json.Serialization;
using AgendaClinic.Api;
using AgendaClinic.Api.Demo;
using AgendaClinic.Api.Errors;
using AgendaClinic.Api.Reminders;
using AgendaClinic.Api.Observability;
using AgendaClinic.Api.OpenApi;
using AgendaClinic.Api.Realtime;
using AgendaClinic.Api.Security;
using AgendaClinic.Api.Serialization;
using AgendaClinic.Api.Validation;
using AgendaClinic.Application;
using AgendaClinic.Application.Abstractions;
using AgendaClinic.Application.Common;
using AgendaClinic.Contracts;
using AgendaClinic.Infrastructure;
using AgendaClinic.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);

// Logging: Serilog, readable text while developing and one JSON object per line everywhere else.
builder.Services.AddSerilog((services, logger) =>
{
    logger.ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "AgendaClinic.Api");
    if (builder.Environment.IsDevelopment())
    {
        logger.WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {CorrelationId}{NewLine}{Exception}", formatProvider: CultureInfo.InvariantCulture);
    }
    else
    {
        logger.WriteTo.Console(new RenderedCompactJsonFormatter());
    }
});

builder.Services.AddApplication(builder.Configuration["Clinic:TimeZone"] ?? ClinicClock.DefaultTimeZoneId);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddMemoryCache();
builder.Services.AddSignalR()
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Replace(ServiceDescriptor.Scoped<IAgendaNotifier, SignalRAgendaNotifier>());

builder.Services.AddAgendaAuthentication(builder.Configuration);

builder.Services.AddValidatorsFromAssemblyContaining<ValidationFilter>(ServiceLifetime.Singleton);
builder.Services.AddControllers(o => o.Filters.Add<ValidationFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// Request dates with an offset are converted to clinic time, not to the server's (UTC on Azure).
builder.Services.AddOptions<Microsoft.AspNetCore.Mvc.JsonOptions>()
    .Configure<IClinicClock>((o, clock) => o.JsonSerializerOptions.Converters.Add(new ClinicDateTimeJsonConverter(clock.TimeZone)));
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    if (ctx.HttpContext.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out var correlationId))
    {
        ctx.ProblemDetails.Extensions["correlationId"] = correlationId;
    }
});
builder.Services.AddExceptionHandler<ScheduleLockTimeoutExceptionHandler>();
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<ClinicKeySecurityTransformer>());

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AgendaDbContext>("database", tags: [HealthEndpoints.ReadyTag]);
var useRateLimiter = builder.Services.AddAgendaRateLimiting(builder.Configuration);

var reminderSettings = builder.Configuration.GetSection(ReminderSettings.Section).Get<ReminderSettings>() ?? new ReminderSettings();
if (reminderSettings.Enabled)
{
    builder.Services.AddSingleton(reminderSettings);
    builder.Services.AddHostedService<ReminderWorker>();
}

if (builder.Configuration.GetValue<int?>("Demo:DailyResetHour") is { } resetHour)
{
    builder.Services.AddHostedService(sp => new DemoResetWorker(
        sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<IClinicClock>(), sp.GetRequiredService<TimeProvider>(),
        resetHour, sp.GetRequiredService<ILogger<DemoResetWorker>>()));
}

var requireHttps = builder.Configuration.GetValue("Http:RequireHttps", true);
var enableSwagger = builder.Configuration.GetValue("Api:EnableSwagger", false);

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    var seedDemoData = app.Configuration.GetValue("Database:SeedDemoData", false);
    await app.Services.InitializeDatabaseAsync(seedDemoData, app.Configuration.GetValue("Database:SeedDemoUsers", seedDemoData));
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging(o =>
{
    // Health probes run every few seconds; keep them out of the normal log level.
    o.GetLevel = (http, _, ex) =>
        ex is not null || http.Response.StatusCode >= 500 ? LogEventLevel.Error
        : http.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase) ? LogEventLevel.Verbose
        : LogEventLevel.Information;
    o.EnrichDiagnosticContext = (diagnostics, http) =>
    {
        if (http.User.FindClinicId() is { } clinicId)
        {
            diagnostics.Set("ClinicId", clinicId);
        }
    };
});
app.UseExceptionHandler();

if (requireHttps)
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

if (useRateLimiter)
{
    app.UseRateLimiter();
}

if (enableSwagger)
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "AgendaClinic API v1");
        o.DocumentTitle = "AgendaClinic API";
    });
}

app.UseAuthentication();
app.UseAuthorization();

app.MapAgendaHealthChecks();
app.MapControllers();
app.MapHub<AgendaHub>(AgendaHubContract.Route);
app.MapWebClient(useRateLimiter);

app.Run();

/// <summary>Entry point; public so integration tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
