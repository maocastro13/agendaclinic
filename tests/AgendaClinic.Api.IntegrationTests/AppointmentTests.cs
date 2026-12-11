using System.Net;
using AgendaClinic.Contracts;
using AgendaClinic.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static AgendaClinic.Api.IntegrationTests.Seed;

namespace AgendaClinic.Api.IntegrationTests;

/// <summary>Each test uses its own doctor/day so they can share one database.</summary>
[Collection(ApiCollection.Name)]
public class AppointmentTests(AgendaApiFactory factory)
{
    private static CreateAppointmentRequest Booking(int doctorId, int patientId, int procedureId, DateTime start) => new()
    {
        DoctorId = doctorId,
        PatientId = patientId,
        ProcedureId = procedureId,
        Start = start,
        Type = AppointmentType.InPerson,
        SendReminder = true,
        Services = new List<string> { "Registro fotográfico" },
    };

    [Fact]
    public async Task Availability_ListsFreeSlotsBeforeBooking()
    {
        var availability = await factory.ClientFor(DevClinicKeys.Usaquen)
            .GetJsonAsync<AvailabilityDto>($"/api/doctors/{DrTorres}/availability?date=2026-12-07&procedureId={Consultation}");

        // Usaquén 08:00–17:00, 30-minute procedure, every 15 minutes → 08:00 … 16:30 = 35 slots.
        availability!.Slots.Should().HaveCount(35);
        availability.Slots.First().Should().Be(Dec(7, 8));
        availability.Slots.Last().Should().Be(Dec(7, 16, 30));
    }

    [Fact]
    public async Task Create_ThenSameSlot_Returns409WithNextAvailableStart()
    {
        var client = factory.ClientFor(DevClinicKeys.Usaquen);

        var created = await client.PostJsonAsync("/api/appointments", Booking(DrTorres, UsaquenPatient, Consultation, Dec(8, 8)));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var appointment = await created.ReadAsync<AppointmentDto>();
        appointment.OccupiedEnd.Should().Be(Dec(8, 8, 40), "30 minutes + 10 minutes of buffer");
        appointment.Services.Should().Equal("Registro fotográfico");

        var conflict = await client.PostJsonAsync("/api/appointments", Booking(DrTorres, UsaquenPatient, Consultation, Dec(8, 8, 15)));

        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await conflict.ReadAsync<ScheduleConflictResponse>();
        body.Violations.Should().ContainSingle(v => v.Code == "Overlap");
        body.NextAvailableStart.Should().Be(Dec(8, 8, 45));
    }

    [Theory]
    [InlineData("2026-12-29T14:00:00Z", 9)] // 14:00 UTC = 09:00 in Bogotá
    [InlineData("2026-12-29T11:00:00-05:00", 11)] // a browser date with Kind=Local
    [InlineData("2026-12-29T13:00:00", 13)] // no offset: already clinic time
    public async Task Create_StartWithOffset_IsReadAsClinicTime(string start, int expectedHour)
    {
        var json = $$"""
            {"doctorId":{{DrMora}},"patientId":{{SalitrePatient}},"procedureId":{{Consultation}},"start":"{{start}}","type":"InPerson","sendReminder":false,"services":[]}
            """;

        var response = await factory.ClientFor(DevClinicKeys.Salitre)
            .PostAsync("/api/appointments", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.Created, "the server may run in UTC, but times are clinic time");
        (await response.ReadAsync<AppointmentDto>()).Start.Should().Be(Dec(29, expectedHour));
    }

    [Fact]
    public async Task NineToTen_Versus_NineThirty_IsRejectedByTheApi()
    {
        var client = factory.ClientFor(DevClinicKeys.Salitre);
        // Filler: 45 min + 15 min buffer → 09:00–10:00.
        (await client.PostJsonAsync("/api/appointments", Booking(DrMora, SalitrePatient, Filler, Dec(7, 9))))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await client.PostJsonAsync("/api/appointments", Booking(DrMora, SalitrePatient, Filler, Dec(7, 9, 30)));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadAsync<ScheduleConflictResponse>()).Violations.Single().Message
            .Should().Be("El médico ya tiene una cita de 09:00 a 10:00.");
    }

    [Fact]
    public async Task TwoSimultaneousBookings_ExactlyOneSucceeds()
    {
        var first = factory.ClientFor(DevClinicKeys.Chico);
        var second = factory.ClientFor(DevClinicKeys.Chico);

        for (var hour = 8; hour <= 12; hour++)
        {
            var start = Dec(10, hour);
            var responses = await Task.WhenAll(
                first.PostJsonAsync("/api/appointments", Booking(DrRincon, ChicoPatient1, Consultation, start)),
                second.PostJsonAsync("/api/appointments", Booking(DrRincon, ChicoPatient2, Consultation, start)));

            responses.Select(r => r.StatusCode).Should().BeEquivalentTo(
                new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, $"only one booking can win at {start:HH:mm}");
        }

        var stored = await factory.QueryDbAsync(db => db.Appointments
            .Where(a => a.DoctorId == DrRincon && a.Start >= Dec(10, 0) && a.Start < Dec(11, 0)).CountAsync());
        stored.Should().Be(5);
    }

    [Fact]
    public async Task OtherClinic_SeesOnlyAnonymousBusyBlocks()
    {
        var chico = factory.ClientFor(DevClinicKeys.Chico);
        var usaquen = factory.ClientFor(DevClinicKeys.Usaquen);
        var created = await (await chico.PostJsonAsync("/api/appointments", Booking(DrPerez, ChicoPatient1, Consultation, Dec(14, 9)))).ReadAsync<AppointmentDto>();

        var response = await usaquen.GetAsync($"/api/appointments?date=2026-12-14&doctorId={DrPerez}");
        var raw = await response.Content.ReadAsStringAsync();
        var agenda = await response.ReadAsync<AgendaDto>();

        agenda.Appointments.Should().BeEmpty();
        agenda.BusyBlocks.Should().ContainSingle().Which.Should().BeEquivalentTo(new BusyBlockDto
        {
            DoctorId = DrPerez,
            Start = Dec(14, 9),
            End = Dec(14, 9, 40),
            Label = "Ocupado – otra sede",
            Kind = BusyBlockKind.OtherClinic,
        });
        raw.Should().NotContain("María").And.NotContain("Consulta");

        (await usaquen.GetAsync($"/api/appointments/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await usaquen.DeleteAsync($"/api/appointments/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var ownView = await chico.GetJsonAsync<AgendaDto>($"/api/appointments?date=2026-12-14&doctorId={DrPerez}");
        ownView!.Appointments.Should().ContainSingle(a => a.PatientName == "María Fernanda Gómez");
    }

    [Fact]
    public async Task TravelTimeBetweenClinics_IsEnforced()
    {
        // Chicó: rhinoplasty 10:00–13:00 + 60 buffer = 14:00, + 25 min to Usaquén = 14:25.
        (await factory.ClientFor(DevClinicKeys.Chico).PostJsonAsync("/api/appointments", Booking(DrPerez, ChicoPatient1, Rhinoplasty, Dec(11, 10))))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await factory.ClientFor(DevClinicKeys.Usaquen)
            .PostJsonAsync("/api/appointments", Booking(DrPerez, UsaquenPatient, Consultation, Dec(11, 14)));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await response.ReadAsync<ScheduleConflictResponse>();
        body.Violations.Should().ContainSingle(v => v.Code == "TravelTime");
        body.NextAvailableStart.Should().Be(Dec(11, 14, 30));
    }

    [Fact]
    public async Task Move_Conflict_Cancel_FreesTheSlot()
    {
        var client = factory.ClientFor(DevClinicKeys.Usaquen);
        var first = await (await client.PostJsonAsync("/api/appointments", Booking(DrTorres, UsaquenPatient, Consultation, Dec(9, 10)))).ReadAsync<AppointmentDto>();
        (await client.PostJsonAsync("/api/appointments", Booking(DrTorres, UsaquenPatient, Consultation, Dec(9, 13)))).StatusCode.Should().Be(HttpStatusCode.Created);

        var update = new UpdateAppointmentRequest { Start = Dec(9, 11), ProcedureId = Consultation, Type = AppointmentType.Virtual };
        var moved = await client.PutJsonAsync($"/api/appointments/{first.Id}", update);
        moved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await moved.ReadAsync<AppointmentDto>()).Should().Match<AppointmentDto>(a => a.Start == Dec(9, 11) && a.Type == AppointmentType.Virtual);

        // Moving 30 minutes later inside its own slot is allowed (it does not conflict with itself).
        (await client.PutJsonAsync($"/api/appointments/{first.Id}", new UpdateAppointmentRequest { Start = Dec(9, 11, 15), ProcedureId = Consultation }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await client.PutJsonAsync($"/api/appointments/{first.Id}", new UpdateAppointmentRequest { Start = Dec(9, 13, 15), ProcedureId = Consultation }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await client.DeleteAsync($"/api/appointments/{first.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.DeleteAsync($"/api/appointments/{first.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound, "it is already cancelled");
        (await client.PostJsonAsync("/api/appointments", Booking(DrTorres, UsaquenPatient, Consultation, Dec(9, 11, 15))))
            .StatusCode.Should().Be(HttpStatusCode.Created, "cancelling frees the slot");
    }

    [Theory]
    [InlineData(30, 11, 9, "PastDate")]           // Monday 2026-11-30, before "now"
    [InlineData(10, 12, 18, "OutsideWorkingHours")] // Thursday after 17:00
    public async Task InvalidTimes_Return409WithTheReason(int day, int month, int hour, string code)
    {
        var start = new DateTime(2026, month, day, hour, 0, 0);

        var response = await factory.ClientFor(DevClinicKeys.Usaquen)
            .PostJsonAsync("/api/appointments", Booking(DrTorres, UsaquenPatient, Consultation, start));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadAsync<ScheduleConflictResponse>()).Violations.Should().Contain(v => v.Code == code);
    }

    [Fact]
    public async Task PatientOfAnotherClinic_CannotBeBooked()
    {
        var response = await factory.ClientFor(DevClinicKeys.Usaquen)
            .PostJsonAsync("/api/appointments", Booking(DrTorres, ChicoPatient1, Consultation, Dec(15, 9)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Booking_DoctorWithManualExternalClinic_QueuesAnonymousReplicationTask()
    {
        var created = await (await factory.ClientFor(DevClinicKeys.Chico)
            .PostJsonAsync("/api/appointments", Booking(DrPerez, ChicoPatient2, Consultation, Dec(16, 11)))).ReadAsync<AppointmentDto>();

        var tasks = await factory.QueryDbAsync(db => db.ReplicationTasks.Where(t => t.AppointmentId == created.Id).ToListAsync());

        tasks.Should().ContainSingle();
        tasks[0].TargetExternalClinic.Should().Be("Clínica Estética del Country");
        tasks[0].Payload.Should().Contain("Dra. Laura Pérez").And.Contain("11:00–11:40").And.NotContain("Juan");
        tasks[0].Done.Should().BeFalse();
    }

    [Fact]
    public async Task DaysWithAppointments_FeedTheCalendarBoldedDates()
    {
        var client = factory.ClientFor(DevClinicKeys.Usaquen);
        (await client.PostJsonAsync("/api/appointments", Booking(DrTorres, UsaquenPatient, Consultation, Dec(17, 15)))).StatusCode.Should().Be(HttpStatusCode.Created);

        var days = await client.GetJsonAsync<List<DateTime>>($"/api/appointments/days?year=2026&month=12&doctorId={DrTorres}");

        days.Should().Contain(new DateTime(2026, 12, 17));
        (await client.GetAsync("/api/appointments/days?year=2026&month=13")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
