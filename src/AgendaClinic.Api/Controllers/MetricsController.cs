using AgendaClinic.Api.Security;
using AgendaClinic.Application.Abstractions;
using AgendaClinic.Application.Services;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Controllers;

/// <summary>Dashboard metrics. Reception sees its own clinic; admins see any clinic or all of them together.</summary>
[Route("api/metrics")]
[Authorize(Policy = AuthPolicies.ManageAgenda)]
public sealed class MetricsController(MetricsQueryService metrics, IClinicClock clock) : ClinicControllerBase
{
    /// <summary>
    /// Metrics between <paramref name="from"/> and <paramref name="to"/> (both inclusive, at most 92 days; default:
    /// the current month). <paramref name="clinicId"/> is ignored for reception, which always gets its own clinic;
    /// admins get every clinic when it is omitted.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<MetricsDto>> Get([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? clinicId, CancellationToken ct)
    {
        var today = clock.Now.Date;
        var start = (from ?? new DateTime(today.Year, today.Month, 1)).Date;
        var end = (to ?? start.AddMonths(1).AddDays(-1)).Date;
        if (end < start || (end - start).TotalDays >= MetricsQueryService.MaxRangeDays)
        {
            ModelState.AddModelError(nameof(to), $"El rango debe ir de 1 a {MetricsQueryService.MaxRangeDays} días.");
            return ValidationProblem(ModelState);
        }

        if (!User.IsInRole(AuthRoles.Admin))
        {
            if (clinicId is { } requested && requested != CallerClinicId)
            {
                return Forbid();
            }

            clinicId = CallerClinicId;
        }

        return await metrics.GetAsync(start, end, clinicId, ct);
    }
}
