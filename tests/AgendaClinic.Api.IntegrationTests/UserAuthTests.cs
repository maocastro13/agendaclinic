using System.Net;
using AgendaClinic.Contracts;
using AgendaClinic.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static AgendaClinic.Api.IntegrationTests.Seed;

namespace AgendaClinic.Api.IntegrationTests;

/// <summary>Users, roles and JWT access tokens (the clinic API key keeps working, see AuthenticationTests).</summary>
[Collection(ApiCollection.Name)]
public class UserAuthTests(AgendaApiFactory factory)
{
    private static CreateAppointmentRequest Booking(int doctorId, int patientId, DateTime start) => new()
    {
        DoctorId = doctorId,
        PatientId = patientId,
        ProcedureId = Consultation,
        Start = start,
        Type = AppointmentType.InPerson,
    };

    [Fact]
    public async Task Login_ReturnsTokenAndUser_AndTheTokenOpensTheApi()
    {
        var session = await factory.LoginAsync(DemoUsers.ReceptionUsaquen);

        session.AccessToken.Should().NotBeNullOrEmpty();
        session.ExpiresAt.Should().Be(AgendaApiFactory.FixedUtcNow.AddMinutes(60));
        session.User.Role.Should().Be(AuthRoles.Reception);
        session.User.ClinicId.Should().Be(Usaquen);
        session.User.ClinicName.Should().Be("Sede Usaquén");
        session.User.AllowedClinicIds.Should().Equal(Usaquen);

        var client = factory.ClientWithToken(session.AccessToken);
        var clinics = await client.GetJsonAsync<List<ClinicDto>>("/api/clinics");
        clinics!.Single(c => c.IsCurrent).Id.Should().Be(Usaquen);
        (await client.GetJsonAsync<CurrentUserDto>("/api/auth/me"))!.Email.Should().Be(DemoUsers.ReceptionUsaquen);
    }

    [Theory]
    [InlineData(DemoUsers.ReceptionChico, "wrong-password")]
    [InlineData("nobody@agendaclinic.demo", DemoUsers.Password)]
    public async Task WrongPasswordOrUnknownEmail_Returns401WithoutTellingThemApart(string email, string password)
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FiveFailedSignIns_LockTheAccount_EvenWithTheRightPassword()
    {
        var client = factory.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            await client.PostJsonAsync("/api/auth/login", new LoginRequest { Email = DemoUsers.DoctorRincon, Password = "wrong" });
        }

        var response = await client.PostJsonAsync("/api/auth/login",
            new LoginRequest { Email = DemoUsers.DoctorRincon, Password = DemoUsers.Password });

        response.StatusCode.Should().Be((HttpStatusCode)423);
    }

    [Fact]
    public async Task ReceptionToken_CanBook()
    {
        var session = await factory.LoginAsync(DemoUsers.ReceptionChico);

        var response = await factory.ClientWithToken(session.AccessToken)
            .PostJsonAsync("/api/appointments", Booking(DrPerez, ChicoPatient1, Dec(21, 9)));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task DoctorToken_IsReadOnly_AndLimitedToTheirOwnAgenda()
    {
        var other = await (await factory.ClientFor(DevClinicKeys.Chico)
            .PostJsonAsync("/api/appointments", Booking(DrRincon, ChicoPatient2, Dec(22, 9)))).ReadAsync<AppointmentDto>();
        var doctor = factory.ClientWithToken((await factory.LoginAsync(DemoUsers.DoctorPerez)).AccessToken);

        (await doctor.PostJsonAsync("/api/appointments", Booking(DrPerez, ChicoPatient1, Dec(21, 11))))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await doctor.GetAsync($"/api/appointments?date=2026-12-22&doctorId={DrRincon}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await doctor.GetAsync($"/api/appointments/{other.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Without doctorId the agenda is narrowed to the caller's own doctor; reception would get every doctor.
        var own = await (await factory.ClientFor(DevClinicKeys.Chico)
            .PostJsonAsync("/api/appointments", Booking(DrPerez, ChicoPatient2, Dec(23, 10)))).ReadAsync<AppointmentDto>();
        (await doctor.GetJsonAsync<AgendaDto>("/api/appointments?date=2026-12-22"))!.Appointments
            .Should().BeEmpty("Dr. Rincón's appointment that day is not hers");
        (await doctor.GetJsonAsync<AgendaDto>("/api/appointments?date=2026-12-23"))!.Appointments
            .Should().ContainSingle(a => a.Id == own.Id);
        (await doctor.GetAsync($"/api/appointments/{own.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Doctor_CanOnlySignInToClinicsWhereTheyWork()
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new LoginRequest { Email = DemoUsers.DoctorPerez, Password = DemoUsers.Password, ClinicId = Salitre });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.LoginAsync(DemoUsers.DoctorPerez, Usaquen)).User.AllowedClinicIds.Should().Equal(Chico, Usaquen);
    }

    [Fact]
    public async Task Admin_CanSwitchToAnyClinic_ReceptionCannot()
    {
        var admin = factory.ClientWithToken((await factory.LoginAsync(DemoUsers.Admin)).AccessToken);
        var switched = await admin.PostJsonAsync("/api/auth/switch-clinic", new SwitchClinicRequest { ClinicId = Salitre });
        switched.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await switched.ReadAsync<AuthSessionDto>();
        session.User.ClinicId.Should().Be(Salitre);
        var clinics = await factory.ClientWithToken(session.AccessToken).GetJsonAsync<List<ClinicDto>>("/api/clinics");
        clinics!.Single(c => c.IsCurrent).Id.Should().Be(Salitre);

        var reception = factory.ClientWithToken((await factory.LoginAsync(DemoUsers.ReceptionSalitre)).AccessToken);
        (await reception.PostJsonAsync("/api/auth/switch-clinic", new SwitchClinicRequest { ClinicId = Chico }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TamperedOrExpiredToken_Returns401()
    {
        var token = (await factory.LoginAsync(DemoUsers.ReceptionChico)).AccessToken;
        (await factory.ClientWithToken(token[..^4] + "AAAA").GetAsync("/api/clinics")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var clock = new FakeTimeProvider(AgendaApiFactory.FixedUtcNow);
        using var later = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        var login = await later.CreateClient().PostJsonAsync("/api/auth/login",
            new LoginRequest { Email = DemoUsers.ReceptionChico, Password = DemoUsers.Password });
        var session = await login.ReadAsync<AuthSessionDto>();
        var client = later.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);
        (await client.GetAsync("/api/clinics")).StatusCode.Should().Be(HttpStatusCode.OK);

        clock.Advance(TimeSpan.FromMinutes(61));

        (await client.GetAsync("/api/clinics")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Hub_AcceptsUserTokens()
    {
        var token = (await factory.LoginAsync(DemoUsers.ReceptionUsaquen)).AccessToken;
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, AgendaHubContract.Route), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();

        await connection.StartAsync();

        connection.State.Should().Be(HubConnectionState.Connected);
    }
}
