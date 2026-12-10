using AgendaClinic.Api.Security;
using AgendaClinic.Application.Services;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Controllers;

/// <summary>Appointments of the calling clinic.</summary>
[Route("api/appointments")]
public sealed class AppointmentsController(AgendaQueryService queries, BookingService booking) : ClinicControllerBase
{
    /// <summary>
    /// Agenda of a day: own appointments with detail and, unless <paramref name="includeBusy"/> is false,
    /// anonymous busy blocks of other clinics and external calendars. Doctors only see their own agenda.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AgendaDto>> GetAgenda([FromQuery] DateTime date, [FromQuery] int? doctorId, [FromQuery] bool includeBusy = true, CancellationToken ct = default)
    {
        if (!TryScopeToCallerDoctor(ref doctorId))
        {
            return Forbid();
        }

        return await queries.GetAgendaAsync(CallerClinicId, date, doctorId, includeBusy, ct);
    }

    /// <summary>Days of the month with own appointments (for bolded dates in the calendar).</summary>
    [HttpGet("days")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<List<DateTime>>> GetDays([FromQuery] int year, [FromQuery] int month, [FromQuery] int? doctorId, CancellationToken ct)
    {
        if (month is < 1 or > 12 || year is < 2000 or > 2100)
        {
            return ValidationProblem("El año o el mes no son válidos.");
        }

        if (!TryScopeToCallerDoctor(ref doctorId))
        {
            return Forbid();
        }

        return await queries.GetDaysWithAppointmentsAsync(CallerClinicId, year, month, doctorId, ct);
    }

    /// <summary>One own appointment. Doctors only see their own appointments.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AppointmentDto>> Get(int id, CancellationToken ct)
    {
        var dto = await queries.GetAppointmentAsync(CallerClinicId, id, ct);
        return dto is not null && (User.FindRestrictedDoctorId() is not { } own || own == dto.DoctorId) ? dto : NotFound();
    }

    /// <summary>Books an appointment. Returns 409 with the next free slot when the time is not available.</summary>
    [Authorize(Policy = AuthPolicies.ManageAgenda)]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ScheduleConflictResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AppointmentDto>> Create(CreateAppointmentRequest request, CancellationToken ct) =>
        ToActionResult(await booking.CreateAsync(CallerClinicId, request, ct), a => CreatedAtAction(nameof(Get), new { id = a.Id }, a));

    /// <summary>Moves or edits an own appointment. Returns 409 with the next free slot when the new time is not available.</summary>
    [Authorize(Policy = AuthPolicies.ManageAgenda)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ScheduleConflictResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AppointmentDto>> Update(int id, UpdateAppointmentRequest request, CancellationToken ct) =>
        ToActionResult(await booking.UpdateAsync(CallerClinicId, id, request, ct));

    /// <summary>Cancels an own appointment (it is kept with status Cancelled).</summary>
    [Authorize(Policy = AuthPolicies.ManageAgenda)]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AppointmentDto>> Cancel(int id, CancellationToken ct) =>
        ToActionResult(await booking.CancelAsync(CallerClinicId, id, ct));
}
