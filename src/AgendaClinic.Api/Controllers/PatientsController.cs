using AgendaClinic.Api.Security;
using AgendaClinic.Application.Services;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Controllers;

/// <summary>Patients of the calling clinic. Patients of other clinics are never visible.</summary>
[Route("api/patients")]
public sealed class PatientsController(CatalogService catalog) : ClinicControllerBase
{
    /// <summary>Searches by name or document.</summary>
    [HttpGet]
    public async Task<ActionResult<List<PatientDto>>> Search([FromQuery] string? search, CancellationToken ct) =>
        await catalog.SearchPatientsAsync(CallerClinicId, search, ct);

    /// <summary>Registers a patient. Name, document and phone are required.</summary>
    [Authorize(Policy = AuthPolicies.ManageAgenda)]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PatientDto>> Create(CreatePatientRequest request, CancellationToken ct) =>
        ToActionResult(await catalog.CreatePatientAsync(CallerClinicId, request, ct), p => Created($"/api/patients/{p.Id}", p));
}
