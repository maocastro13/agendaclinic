using System.Net;
using AgendaClinic.Application.Services;
using AgendaClinic.Contracts;
using AgendaClinic.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static AgendaClinic.Api.IntegrationTests.Seed;

namespace AgendaClinic.Api.IntegrationTests;

/// <summary>
/// Metrics use February 2027 and reminders use 1–3 December 2026; no other test books on those days, so the figures
/// are exact even though the database is shared.
/// </summary>
[Collection(ApiCollection.Name)]
public class MetricsAndReminderTests(AgendaApiFactory factory)
{
    private static DateTime Feb(int day, int hour, int minute = 0) => new(2027, 2, day, hour, minute, 0);

    private static CreateAppointmentRequest Booking(int doctorId, int patientId, int procedureId, DateTime start,
        AppointmentType type = AppointmentType.InPerson, bool reminder = true) => new()
    {
        DoctorId = doctorId,
        PatientId = patientId,
        ProcedureId = procedureId,
        Start = start,
        Type = type,
        SendReminder = reminder,
    };

    private static async Task<AppointmentDto> BookAsync(HttpClient client, CreateAppointmentRequest request)
    {
        var response = await client.PostJsonAsync("/api/appointments", request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await response.ReadAsync<AppointmentDto>();
    }

    private async Task<int> DispatchAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ReminderDispatcher>().DispatchDueAsync(ReminderDispatcher.DefaultLead);
    }

    [Fact]
    public async Task Metrics_ComputeOccupancyCancellationsAndTopProcedures_ForTheCallersClinic()
    {
        var usaquen = factory.ClientFor(DevClinicKeys.Usaquen);
        await BookAsync(usaquen, Booking(DrTorres, UsaquenPatient, Consultation, Feb(1, 9)));                          // 40 min
        await BookAsync(usaquen, Booking(DrTorres, UsaquenPatient, Filler, Feb(2, 10)));                               // 60 min
        await BookAsync(usaquen, Booking(DrTorres, UsaquenPatient, Consultation, Feb(3, 11), AppointmentType.Virtual)); // 40 min
        var cancelled = await BookAsync(usaquen, Booking(DrTorres, UsaquenPatient, Consultation, Feb(4, 9)));
        (await usaquen.DeleteAsync(new Uri($"/api/appointments/{cancelled.Id}", UriKind.Relative))).EnsureSuccessStatusCode();

        var metrics = (await usaquen.GetJsonAsync<MetricsDto>("/api/metrics?from=2027-02-01&to=2027-02-05&clinicId=2"))!;

        metrics.ClinicId.Should().Be(Usaquen);
        metrics.Appointments.Should().Be(3);
        metrics.Cancelled.Should().Be(1);
        metrics.CancellationRate.Should().Be(0.25);
        metrics.VirtualShare.Should().BeApproximately(1 / 3d, 0.0001);
        metrics.AppointmentsPerDay.Select(d => d.Count).Should().Equal(1, 1, 1, 0, 0);

        // Usaquén schedules, Mon 1 – Fri 5: Torres 5 × 9 h = 2700 min; Pérez 3 × 4 h + 2 × 4 h = 1200 min.
        var torres = metrics.OccupancyByDoctor.Should().ContainSingle(o => o.DoctorId == DrTorres).Subject;
        torres.ScheduledMinutes.Should().Be(2700);
        torres.BookedMinutes.Should().Be(140);
        metrics.OccupancyByDoctor.Should().ContainSingle(o => o.DoctorId == DrPerez).Which.ScheduledMinutes.Should().Be(1200);
        metrics.OccupancyByDoctor.Should().OnlyContain(o => o.ClinicId == Usaquen);
        metrics.Occupancy.Should().BeApproximately(140 / 3900d, 0.0001);

        var consultation = await factory.QueryDbAsync(db => db.Procedures.Where(p => p.Id == Consultation).Select(p => p.Name).SingleAsync());
        metrics.TopProcedures[0].Should().BeEquivalentTo(new NamedCountDto { Name = consultation, Count = 2 });
    }

    [Fact]
    public async Task Metrics_ReceptionCannotReadAnotherClinic_AdminCanReadAll_DoctorCannotRead()
    {
        var chico = factory.ClientFor(DevClinicKeys.Chico);
        (await chico.GetAsync(new Uri("/api/metrics?from=2027-03-01&to=2027-03-07&clinicId=2", UriKind.Relative)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await chico.GetAsync(new Uri("/api/metrics?from=2027-03-07&to=2027-03-01", UriKind.Relative)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var admin = factory.ClientWithToken((await factory.LoginAsync(DemoUsers.Admin)).AccessToken);
        var all = (await admin.GetJsonAsync<MetricsDto>("/api/metrics?from=2027-03-01&to=2027-03-07"))!;
        all.ClinicId.Should().BeNull();
        all.OccupancyByDoctor.Select(o => o.ClinicId).Distinct().Should().BeEquivalentTo([Chico, Usaquen, Salitre]);

        var doctor = factory.ClientWithToken((await factory.LoginAsync(DemoUsers.DoctorPerez)).AccessToken);
        (await doctor.GetAsync(new Uri("/api/metrics", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Reminders_GoOutOncePerStart_SkipCancelledAndOptedOut_AndFollowAMove()
    {
        var chico = factory.ClientFor(DevClinicKeys.Chico);
        // "Now" is Tue 1 Dec 08:00; Rincón works in Chicó on Tuesdays and Thursdays 08–17.
        var due = await BookAsync(chico, Booking(DrRincon, ChicoPatient1, Consultation, Dec(1, 15)));
        var optedOut = await BookAsync(chico, Booking(DrRincon, ChicoPatient2, Consultation, Dec(1, 16), reminder: false));
        var cancelled = await BookAsync(chico, Booking(DrRincon, ChicoPatient2, Consultation, Dec(1, 10)));
        var tooFar = await BookAsync(chico, Booking(DrRincon, ChicoPatient2, Consultation, Dec(3, 9)));
        (await chico.DeleteAsync(new Uri($"/api/appointments/{cancelled.Id}", UriKind.Relative))).EnsureSuccessStatusCode();

        (await DispatchAsync()).Should().Be(1);
        (await DispatchAsync()).Should().Be(0, "a reminder is sent once per appointment and start");

        var outbox = (await chico.GetJsonAsync<List<ReminderDto>>("/api/reminders"))!;
        var reminder = outbox.Should().ContainSingle(r => r.AppointmentId == due.Id).Subject;
        reminder.Channel.Should().Be(ReminderChannel.Email, "the patient has an e-mail address");
        reminder.Recipient.Should().Be("maria.gomez@example.com");
        reminder.Status.Should().Be(ReminderStatus.Sent);
        reminder.Body.Should().Contain("Hola María").And.Contain("Dr. Andrés Rincón").And.Contain("martes 1 de diciembre a las 15:00");
        outbox.Should().NotContain(r => r.AppointmentId == optedOut.Id || r.AppointmentId == cancelled.Id || r.AppointmentId == tooFar.Id);

        var moved = await chico.PutJsonAsync($"/api/appointments/{due.Id}", new UpdateAppointmentRequest
        {
            Start = Dec(1, 14), ProcedureId = Consultation, Type = AppointmentType.InPerson, SendReminder = true,
        });
        moved.EnsureSuccessStatusCode();
        (await DispatchAsync()).Should().Be(1, "the new time gets its own reminder");

        (await factory.QueryDbAsync(db => db.Reminders.Where(r => r.AppointmentId == due.Id).Select(r => r.AppointmentStart).ToListAsync()))
            .Should().BeEquivalentTo([Dec(1, 15), Dec(1, 14)]);
        (await factory.ClientFor(DevClinicKeys.Usaquen).GetJsonAsync<List<ReminderDto>>("/api/reminders"))!
            .Should().NotContain(r => r.AppointmentId == due.Id, "the outbox is private to the clinic");
    }
}
