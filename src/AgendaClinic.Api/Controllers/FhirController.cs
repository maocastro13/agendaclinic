using System.Globalization;
using AgendaClinic.Api.Security;
using AgendaClinic.Infrastructure.Fhir;
using Hl7.Fhir.Model;
using Hl7.Fhir.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Controllers;

/// <summary>
/// Read-only FHIR R4 facade (<c>application/fhir+json</c>) for interoperability with other health systems. Same
/// authentication and clinic scoping as the JSON API; only Admin and Reception may read clinical data.
/// </summary>
[ApiController]
[Route("fhir")]
[Authorize(Policy = AuthPolicies.ManageAgenda)]
public sealed class FhirController(FhirResourceService fhir) : ControllerBase
{
    /// <summary>FHIR JSON media type.</summary>
    public const string FhirJson = "application/fhir+json";

    private int CallerClinicId => User.GetClinicId();

    private string BaseUrl => $"{Request.Scheme}://{Request.Host}{Request.PathBase}/fhir";

    /// <summary>CapabilityStatement (public, as FHIR clients read it before authenticating).</summary>
    [AllowAnonymous]
    [HttpGet("metadata")]
    public IActionResult Metadata() => Fhir(fhir.Capabilities());

    /// <summary>A patient of the caller's clinic.</summary>
    [HttpGet("Patient/{id:int}")]
    public async Task<IActionResult> Patient(int id, CancellationToken ct) =>
        FhirOrNotFound(await fhir.GetPatientAsync(CallerClinicId, id, ct), "Patient", id);

    /// <summary>A doctor.</summary>
    [HttpGet("Practitioner/{id:int}")]
    public async Task<IActionResult> Practitioner(int id, CancellationToken ct) =>
        FhirOrNotFound(await fhir.GetPractitionerAsync(id, ct), "Practitioner", id);

    /// <summary>An appointment of the caller's clinic.</summary>
    [HttpGet("Appointment/{id:int}")]
    public async Task<IActionResult> Appointment(int id, CancellationToken ct) =>
        FhirOrNotFound(await fhir.GetAppointmentAsync(CallerClinicId, id, ct), "Appointment", id);

    /// <summary>Searches appointments of the caller's clinic by day (<c>date=yyyy-MM-dd</c>) and doctor (<c>practitioner=1</c> or <c>Practitioner/1</c>).</summary>
    [HttpGet("Appointment")]
    public async Task<IActionResult> SearchAppointments([FromQuery] string? date, [FromQuery] string? practitioner, CancellationToken ct)
    {
        DateTime? day = null;
        if (!string.IsNullOrEmpty(date))
        {
            var value = date.StartsWith("eq", StringComparison.Ordinal) ? date[2..] : date;
            if (!DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return Fhir(FhirMapper.Error(OperationOutcome.IssueType.Invalid, "date must be yyyy-MM-dd."), StatusCodes.Status400BadRequest);
            }

            day = parsed;
        }

        int? doctorId = null;
        if (!string.IsNullOrEmpty(practitioner))
        {
            var value = practitioner.StartsWith("Practitioner/", StringComparison.Ordinal) ? practitioner["Practitioner/".Length..] : practitioner;
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                return Fhir(FhirMapper.Error(OperationOutcome.IssueType.Invalid, "practitioner must be an id or Practitioner/{id}."), StatusCodes.Status400BadRequest);
            }

            doctorId = parsed;
        }

        var appointments = await fhir.SearchAppointmentsAsync(CallerClinicId, day, doctorId, ct);
        return Fhir(FhirMapper.ToSearchBundle(appointments, BaseUrl));
    }

    private static ContentResult FhirOrNotFound(Resource? resource, string type, int id) =>
        resource is null
            ? Fhir(FhirMapper.Error(OperationOutcome.IssueType.NotFound, $"{type}/{id} was not found."), StatusCodes.Status404NotFound)
            : Fhir(resource);

    private static ContentResult Fhir(Resource resource, int status = StatusCodes.Status200OK) =>
        new() { Content = resource.ToJson(), ContentType = FhirJson, StatusCode = status };
}
