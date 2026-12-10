using Hl7.Fhir.Model;
using DomainAppointment = AgendaClinic.Domain.Entities.Appointment;
using DomainDoctor = AgendaClinic.Domain.Entities.Doctor;
using DomainPatient = AgendaClinic.Domain.Entities.Patient;
using DomainStatus = AgendaClinic.Domain.Enums.AppointmentStatus;
using DomainType = AgendaClinic.Domain.Enums.AppointmentType;

namespace AgendaClinic.Infrastructure.Fhir;

/// <summary>
/// Maps the domain to FHIR R4 resources (read-only). Pure functions: no database, no clock, so they are unit tested
/// against the Firely model.
/// </summary>
public static class FhirMapper
{
    /// <summary>Identifier system of the patients' national ID documents.</summary>
    public const string DocumentSystem = "urn:agendaclinic:document-id";

    /// <summary>Maps a patient; the owning clinic becomes the managing organization.</summary>
    public static Patient ToPatient(DomainPatient patient, string clinicName)
    {
        ArgumentNullException.ThrowIfNull(patient);
        var resource = new Patient
        {
            Id = Id(patient.Id),
            Active = true,
            Identifier = [new Identifier(DocumentSystem, patient.DocumentId) { Use = Identifier.IdentifierUse.Official }],
            Name = [new HumanName { Text = patient.FullName, Use = HumanName.NameUse.Official }],
            Telecom = [new ContactPoint(ContactPoint.ContactPointSystem.Phone, ContactPoint.ContactPointUse.Mobile, patient.Phone)],
            ManagingOrganization = new ResourceReference($"Organization/{Id(patient.ClinicId)}", clinicName),
        };
        if (!string.IsNullOrWhiteSpace(patient.Email))
        {
            resource.Telecom.Add(new ContactPoint(ContactPoint.ContactPointSystem.Email, ContactPoint.ContactPointUse.Home, patient.Email));
        }

        return resource;
    }

    /// <summary>Maps a doctor; the specialty goes to the qualification text.</summary>
    public static Practitioner ToPractitioner(DomainDoctor doctor)
    {
        ArgumentNullException.ThrowIfNull(doctor);
        return new Practitioner
        {
            Id = Id(doctor.Id),
            Active = true,
            Name = [new HumanName { Text = doctor.FullName }],
            Qualification = [new Practitioner.QualificationComponent { Code = new CodeableConcept { Text = doctor.Specialty } }],
        };
    }

    /// <summary>
    /// Maps an appointment loaded with its patient, doctor, procedure and clinic. Times are wall-clock times of the
    /// clinics, so they are given the offset of <paramref name="timeZone"/> on that date.
    /// </summary>
    public static Appointment ToAppointment(DomainAppointment appointment, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        ArgumentNullException.ThrowIfNull(timeZone);

        var participants = new List<Appointment.ParticipantComponent>
        {
            Participant($"Patient/{Id(appointment.PatientId)}", appointment.Patient?.FullName),
            Participant($"Practitioner/{Id(appointment.DoctorId)}", appointment.Doctor?.FullName),
        };
        if (appointment.Type == DomainType.InPerson)
        {
            participants.Add(Participant($"Location/{Id(appointment.ClinicId)}", appointment.Clinic?.Name));
        }

        return new Appointment
        {
            Id = Id(appointment.Id),
            Status = appointment.Status switch
            {
                DomainStatus.Cancelled => Appointment.AppointmentStatus.Cancelled,
                DomainStatus.Fulfilled => Appointment.AppointmentStatus.Fulfilled,
                _ => Appointment.AppointmentStatus.Booked,
            },
            ServiceType = [new CodeableConcept { Text = appointment.Procedure?.Name }],
            AppointmentType = new CodeableConcept { Text = appointment.Type == DomainType.Virtual ? "Virtual" : "Presencial" },
            Start = WithOffset(appointment.Start, timeZone),
            End = WithOffset(appointment.End, timeZone),
            MinutesDuration = (int)(appointment.End - appointment.Start).TotalMinutes,
            Comment = appointment.Notes,
            Participant = participants,
        };
    }

    /// <summary>A searchset bundle with the full URL of every entry.</summary>
    public static Bundle ToSearchBundle(IEnumerable<Resource> resources, string baseUrl)
    {
        var bundle = new Bundle { Type = Bundle.BundleType.Searchset };
        foreach (var resource in resources)
        {
            bundle.Entry.Add(new Bundle.EntryComponent
            {
                FullUrl = $"{baseUrl.TrimEnd('/')}/{resource.TypeName}/{resource.Id}",
                Resource = resource,
                Search = new Bundle.SearchComponent { Mode = Bundle.SearchEntryMode.Match },
            });
        }

        bundle.Total = bundle.Entry.Count;
        return bundle;
    }

    /// <summary>What this server supports: read of Patient, Practitioner and Appointment, and Appointment search.</summary>
    public static CapabilityStatement Capabilities(DateTimeOffset now) => new()
    {
        Status = PublicationStatus.Active,
        Date = now.ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture),
        Kind = CapabilityStatementKind.Instance,
        Software = new CapabilityStatement.SoftwareComponent { Name = "AgendaClinic" },
        FhirVersion = FHIRVersion.N4_0_1,
        Format = ["application/fhir+json"],
        Rest =
        [
            new CapabilityStatement.RestComponent
            {
                Mode = CapabilityStatement.RestfulCapabilityMode.Server,
                Documentation = "Read-only. Every resource is limited to the caller's clinic (bearer token or X-Clinic-Key).",
                Resource =
                [
                    ReadOnly(ResourceType.Patient),
                    ReadOnly(ResourceType.Practitioner),
                    ReadOnly(ResourceType.Appointment,
                        new CapabilityStatement.SearchParamComponent { Name = "date", Type = SearchParamType.Date, Documentation = "Day of the appointment (yyyy-MM-dd)." },
                        new CapabilityStatement.SearchParamComponent { Name = "practitioner", Type = SearchParamType.Reference }),
                ],
            },
        ],
    };

    /// <summary>An OperationOutcome with one error.</summary>
    public static OperationOutcome Error(OperationOutcome.IssueType type, string message) => new()
    {
        Issue = [new OperationOutcome.IssueComponent { Severity = OperationOutcome.IssueSeverity.Error, Code = type, Diagnostics = message }],
    };

    private static CapabilityStatement.ResourceComponent ReadOnly(ResourceType type, params CapabilityStatement.SearchParamComponent[] search)
    {
        var interactions = new List<CapabilityStatement.ResourceInteractionComponent>
        {
            new() { Code = CapabilityStatement.TypeRestfulInteraction.Read },
        };
        if (search.Length > 0)
        {
            interactions.Add(new() { Code = CapabilityStatement.TypeRestfulInteraction.SearchType });
        }

        return new CapabilityStatement.ResourceComponent { Type = type.ToString(), Interaction = interactions, SearchParam = search.ToList() };
    }

    private static Appointment.ParticipantComponent Participant(string reference, string? display) => new()
    {
        Actor = new ResourceReference(reference, display),
        Required = Appointment.ParticipantRequired.Required,
        Status = ParticipationStatus.Accepted,
    };

    private static DateTimeOffset WithOffset(DateTime wallClock, TimeZoneInfo timeZone) =>
        new(DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified), timeZone.GetUtcOffset(wallClock));

    private static string Id(int id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
