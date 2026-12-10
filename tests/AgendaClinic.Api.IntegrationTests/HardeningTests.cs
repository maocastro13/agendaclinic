using System.Net;
using System.Text.Json;
using AgendaClinic.Application.Abstractions;
using AgendaClinic.Contracts;
using AgendaClinic.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static AgendaClinic.Api.IntegrationTests.Seed;

namespace AgendaClinic.Api.IntegrationTests;

/// <summary>Health checks, boundary validation, lock timeouts, correlation ids and rate limiting.</summary>
[Collection(ApiCollection.Name)]
public class HardeningTests(AgendaApiFactory factory)
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthEndpoints_AreAnonymousAndHealthy(string path)
    {
        var response = await factory.CreateClient().GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("status").GetString().Should().Be("Healthy");
    }

    [Fact]
    public async Task ReadinessCheck_IncludesTheDatabase()
    {
        var response = await factory.CreateClient().GetAsync("/health/ready");

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("checks").TryGetProperty("database", out _).Should().BeTrue();
    }

    [Fact]
    public async Task InvalidAppointmentBody_Returns400WithFieldErrors_BeforeTouchingTheAgenda()
    {
        var request = new CreateAppointmentRequest
        {
            DoctorId = 0,
            PatientId = UsaquenPatient,
            ProcedureId = Consultation,
            Start = Dec(9, 9),
            Notes = new string('x', 501),
            Services = ["Registro fotográfico", ""],
        };

        var response = await factory.ClientFor(DevClinicKeys.Usaquen).PostJsonAsync("/api/appointments", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.ReadAsync<ValidationProblemDetails>();
        problem.Errors.Keys.Should().Contain(["DoctorId", "Notes", "Services[1]"]);
    }

    [Fact]
    public async Task PatientWithMalformedEmail_Returns400()
    {
        var request = new CreatePatientRequest
        {
            FullName = "Paciente Correo",
            DocumentId = "CC-555",
            Phone = "300 555 0000",
            Email = "no-es-un-correo",
        };

        var response = await factory.ClientFor(DevClinicKeys.Salitre).PostJsonAsync("/api/patients", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadAsync<ValidationProblemDetails>()).Errors.Should().ContainKey("Email");
    }

    [Fact]
    public async Task LockTimeout_Returns503WithRetryAfter()
    {
        using var busy = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddScoped<IDoctorScheduleLock, AlwaysBusyLock>()));
        var client = busy.CreateClient();
        client.DefaultRequestHeaders.Add(ApiConventions.ClinicKeyHeader, DevClinicKeys.Usaquen);

        var response = await client.PostJsonAsync("/api/appointments", new CreateAppointmentRequest
        {
            DoctorId = DrTorres,
            PatientId = UsaquenPatient,
            ProcedureId = Consultation,
            Start = Dec(10, 9),
            Type = AppointmentType.InPerson,
        });

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromSeconds(2));
        var count = await factory.QueryDbAsync(db => Task.FromResult(db.Appointments.Count(a => a.DoctorId == DrTorres && a.Start == Dec(10, 9))));
        count.Should().Be(0);
    }

    [Fact]
    public async Task CorrelationId_IsEchoedWhenSafe_AndGeneratedOtherwise()
    {
        var client = factory.CreateClient();

        var echoed = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        echoed.Headers.Add("X-Correlation-ID", "abc-123");
        (await client.SendAsync(echoed)).Headers.GetValues("X-Correlation-ID").Single().Should().Be("abc-123");

        var forged = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        forged.Headers.TryAddWithoutValidation("X-Correlation-ID", "bad value\twith spaces");
        (await client.SendAsync(forged)).Headers.GetValues("X-Correlation-ID").Single()
            .Should().NotBe("bad value\twith spaces").And.MatchRegex("^[0-9a-f]{32}$");
    }

    [Fact]
    public async Task RateLimiter_Returns429AfterThePermitLimit()
    {
        using var limited = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("RateLimiting:Enabled", "true");
            b.UseSetting("RateLimiting:PermitLimit", "2");
            b.UseSetting("RateLimiting:WindowSeconds", "60");
        });
        var client = limited.CreateClient();

        (await client.GetAsync("/health/live")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/health/live")).StatusCode.Should().Be(HttpStatusCode.OK);
        var third = await client.GetAsync("/health/live");

        third.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        third.Headers.RetryAfter.Should().NotBeNull();
    }

    private sealed class AlwaysBusyLock : IDoctorScheduleLock
    {
        public Task<IDoctorLockScope> AcquireAsync(int doctorId, CancellationToken cancellationToken = default) =>
            throw new ScheduleLockTimeoutException($"Doctor {doctorId} is busy (test).");
    }
}
