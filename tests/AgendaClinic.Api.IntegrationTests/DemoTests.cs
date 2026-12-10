using AgendaClinic.Api.Demo;
using AgendaClinic.Application.Common;
using AgendaClinic.Contracts;
using AgendaClinic.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static AgendaClinic.Api.IntegrationTests.Seed;

namespace AgendaClinic.Api.IntegrationTests;

/// <summary>Clinic time must not depend on the server's time zone: containers run in UTC.</summary>
public class ClinicTimeTests
{
    private static readonly TimeZoneInfo Bogota = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");

    [Fact]
    public void ClinicClock_OnAUtcServer_StillReturnsBogotaTime()
    {
        var utcServer = new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 2, 0, 0, TimeSpan.Zero));
        utcServer.SetLocalTimeZone(TimeZoneInfo.Utc);

        new ClinicClock(utcServer, Bogota).Now.Should().Be(Dec(1, 21), "02:00 UTC is 21:00 of the previous day in Bogotá");
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 24)]
    [InlineData(4, 23)]
    public void DemoReset_RunsAtTheNextResetHour(int hourNow, int expectedHours) =>
        DemoResetWorker.DelayUntilNext(Dec(1, hourNow), 3).Should().Be(TimeSpan.FromHours(expectedHours));
}

/// <summary>The nightly reset deletes everything a visitor created. Uses its own database because it wipes appointments.</summary>
public sealed class DemoResetTests(AgendaApiFactory factory) : IClassFixture<AgendaApiFactory>
{
    [Fact]
    public async Task Reset_RemovesVisitorData_AndSeedsFromTheClinicsTomorrow_OnAUtcServer()
    {
        var chico = factory.ClientFor(DevClinicKeys.Chico);
        var patient = await (await chico.PostJsonAsync("/api/patients",
            new CreatePatientRequest { FullName = "Visitante Demo", DocumentId = "999001", Phone = "3000000000" })).ReadAsync<PatientDto>();
        var booked = await (await chico.PostJsonAsync("/api/appointments", new CreateAppointmentRequest
        {
            DoctorId = DrPerez, PatientId = patient.Id, ProcedureId = Consultation, Start = Dec(2, 9),
        })).ReadAsync<AppointmentDto>();

        // 02:00 UTC on 2 Dec is still 1 Dec in Bogotá: the demo must start on the clinics' tomorrow (2 Dec), not on 3 Dec.
        factory.Clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        factory.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 2, 2, 0, 0, TimeSpan.Zero));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().ResetAsync();
        }

        var appointments = await factory.QueryDbAsync(db => db.Appointments.AsNoTracking().ToListAsync());
        appointments.Should().NotBeEmpty().And.NotContain(a => a.Id == booked.Id);
        appointments.Min(a => a.Start.Date).Should().Be(new DateTime(2026, 12, 2));
        (await factory.QueryDbAsync(db => db.Patients.AnyAsync(p => p.Id == patient.Id))).Should().BeFalse();
        (await factory.QueryDbAsync(db => db.Patients.CountAsync())).Should().Be(9, "the seeded patients stay");
    }
}
