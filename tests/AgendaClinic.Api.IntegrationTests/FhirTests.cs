// Firely annotates most FHIR elements as nullable; the assertions below fail clearly when one is missing.
#nullable disable

using System.Net;
using System.Net.Http.Headers;
using AgendaClinic.Contracts;
using AgendaClinic.Infrastructure.Fhir;
using AgendaClinic.Infrastructure.Persistence;
using FluentAssertions;
using Hl7.Fhir.Model;
using Hl7.Fhir.Serialization;
using static AgendaClinic.Api.IntegrationTests.Seed;
using DomainAppointment = AgendaClinic.Domain.Entities.Appointment;
using DomainPatient = AgendaClinic.Domain.Entities.Patient;
using Task = System.Threading.Tasks.Task;

namespace AgendaClinic.Api.IntegrationTests;

/// <summary>Pure mapping tests: every resource must survive a round trip through the Firely R4 parser.</summary>
public class FhirMapperTests
{
    private static readonly TimeZoneInfo Bogota = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");

    private static T RoundTrip<T>(T resource) where T : Resource => new FhirJsonDeserializer().Deserialize<T>(resource.ToJson());

    [Fact]
    public void Appointment_UsesTheClinicOffset_AndMapsStatusAndParticipants()
    {
        var appointment = new DomainAppointment
        {
            Id = 42, DoctorId = 1, ClinicId = 2, PatientId = 4, Start = Dec(7, 9), End = Dec(7, 9, 30),
            Status = Domain.Enums.AppointmentStatus.Cancelled, Type = Domain.Enums.AppointmentType.InPerson,
            Patient = new DomainPatient { FullName = "Carlos Eduardo Vargas" },
            Procedure = new Domain.Entities.Procedure { Name = "Consulta" },
            Clinic = new Domain.Entities.Clinic { Name = "Sede Usaquén" },
        };

        var fhir = RoundTrip(FhirMapper.ToAppointment(appointment, Bogota));

        fhir.Id.Should().Be("42");
        fhir.Status.Should().Be(Appointment.AppointmentStatus.Cancelled);
        fhir.Start.Should().Be(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.FromHours(-5)));
        fhir.MinutesDuration.Should().Be(30);
        fhir.ServiceType.Single().Text.Should().Be("Consulta");
        fhir.Participant.Select(p => p.Actor.Reference).Should().Equal("Patient/4", "Practitioner/1", "Location/2");
        fhir.Participant[0].Actor.Display.Should().Be("Carlos Eduardo Vargas");
    }

    [Fact]
    public void VirtualAppointment_HasNoLocation()
    {
        var fhir = FhirMapper.ToAppointment(new DomainAppointment { Start = Dec(7, 9), End = Dec(7, 9, 30), Type = Domain.Enums.AppointmentType.Virtual }, Bogota);

        fhir.Participant.Should().NotContain(p => p.Actor.Reference.StartsWith("Location/", StringComparison.Ordinal));
        fhir.AppointmentType.Text.Should().Be("Virtual");
    }

    [Fact]
    public void Patient_CarriesDocumentPhoneEmailAndOwningClinic()
    {
        var patient = new DomainPatient { Id = 1, ClinicId = 1, FullName = "María Fernanda Gómez", DocumentId = "52418736", Phone = "3105551201", Email = "maria.gomez@example.com" };

        var fhir = RoundTrip(FhirMapper.ToPatient(patient, "Sede Chicó"));

        fhir.Identifier.Single().Should().BeEquivalentTo(new { System = FhirMapper.DocumentSystem, Value = "52418736" }, o => o.ExcludingMissingMembers());
        fhir.Name.Single().Text.Should().Be("María Fernanda Gómez");
        fhir.Telecom.Select(t => t.Value).Should().Equal("3105551201", "maria.gomez@example.com");
        fhir.ManagingOrganization.Reference.Should().Be("Organization/1");
    }

    [Fact]
    public void CapabilityStatement_DeclaresR4ReadOnlyResources()
    {
        var fhir = RoundTrip(FhirMapper.Capabilities(DateTimeOffset.UnixEpoch));

        fhir.FhirVersion.Should().Be(FHIRVersion.N4_0_1);
        fhir.Rest.Single().Resource.Select(r => r.Type).Should().Equal("Patient", "Practitioner", "Appointment");
        fhir.Rest.Single().Resource.SelectMany(r => r.Interaction).Select(i => i.Code)
            .Should().OnlyContain(c => c == CapabilityStatement.TypeRestfulInteraction.Read || c == CapabilityStatement.TypeRestfulInteraction.SearchType);
    }
}

/// <summary>The FHIR endpoints over HTTP. Bookings use Wednesday 2 December, which no other test touches.</summary>
[Collection(ApiCollection.Name)]
public class FhirEndpointTests(AgendaApiFactory factory)
{
    private static async Task<T> ReadFhirAsync<T>(HttpResponseMessage response) where T : Resource
    {
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/fhir+json");
        return new FhirJsonDeserializer().Deserialize<T>(await response.Content.ReadAsStringAsync());
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Metadata_IsPublic()
    {
        var response = await factory.CreateClient().GetAsync(Url("/fhir/metadata"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadFhirAsync<CapabilityStatement>(response)).FhirVersion.Should().Be(FHIRVersion.N4_0_1);
    }

    [Fact]
    public async Task AppointmentSearch_ReturnsOnlyTheCallersClinic_AsASearchsetBundle()
    {
        var chico = factory.ClientFor(DevClinicKeys.Chico);
        var booking = await chico.PostJsonAsync("/api/appointments", new CreateAppointmentRequest
        {
            DoctorId = DrPerez, PatientId = ChicoPatient1, ProcedureId = Consultation, Start = Dec(2, 10), Type = AppointmentType.Virtual,
        });
        booking.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await booking.ReadAsync<AppointmentDto>();
        (await factory.ClientFor(DevClinicKeys.Usaquen).PostJsonAsync("/api/appointments", new CreateAppointmentRequest
        {
            DoctorId = DrTorres, PatientId = UsaquenPatient, ProcedureId = Consultation, Start = Dec(2, 10),
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var bundle = await ReadFhirAsync<Bundle>(await chico.GetAsync(Url("/fhir/Appointment?date=2026-12-02")));

        bundle.Type.Should().Be(Bundle.BundleType.Searchset);
        bundle.Total.Should().Be(1, "Usaquén's booking of the same day is not visible to Chicó");
        var appointment = (Appointment)bundle.Entry.Single().Resource;
        appointment.Id.Should().Be(created.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        bundle.Entry.Single().FullUrl.Should().EndWith($"/fhir/Appointment/{created.Id}");

        (await ReadFhirAsync<Bundle>(await chico.GetAsync(Url($"/fhir/Appointment?date=2026-12-02&practitioner=Practitioner/{DrRincon}")))).Total.Should().Be(0);
        (await chico.GetAsync(Url($"/fhir/Appointment/{created.Id}"))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.ClientFor(DevClinicKeys.Usaquen).GetAsync(Url($"/fhir/Appointment/{created.Id}"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Patient_OfAnotherClinic_IsNotFound_WithAnOperationOutcome()
    {
        var chico = factory.ClientFor(DevClinicKeys.Chico);

        (await ReadFhirAsync<Patient>(await chico.GetAsync(Url($"/fhir/Patient/{ChicoPatient1}")))).Name.Single().Text.Should().Be("María Fernanda Gómez");

        var other = await chico.GetAsync(Url($"/fhir/Patient/{UsaquenPatient}"));
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadFhirAsync<OperationOutcome>(other)).Issue.Single().Code.Should().Be(OperationOutcome.IssueType.NotFound);

        (await ReadFhirAsync<Practitioner>(await chico.GetAsync(Url($"/fhir/Practitioner/{DrTorres}")))).Name.Single().Text.Should().Be("Dra. Camila Torres");
    }

    [Fact]
    public async Task InvalidSearch_IsRejected_AndDoctorsCannotReadClinicalData()
    {
        var chico = factory.ClientFor(DevClinicKeys.Chico);
        (await chico.GetAsync(Url("/fhir/Appointment?date=02-12-2026"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await factory.CreateClient().GetAsync(Url($"/fhir/Patient/{ChicoPatient1}"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var doctor = factory.ClientWithToken((await factory.LoginAsync(DemoUsers.DoctorPerez)).AccessToken);
        doctor.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/fhir+json"));
        (await doctor.GetAsync(Url($"/fhir/Patient/{ChicoPatient1}"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
