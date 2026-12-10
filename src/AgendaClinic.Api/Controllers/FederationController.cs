using AgendaClinic.Api.Security;
using AgendaClinic.Application.Services;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Controllers;

/// <summary>Federated agenda: busy-time iCalendar feed, .ics import and the manual replication queue.</summary>
[Route("api")]
public sealed class FederationController(FederationService federation) : ClinicControllerBase
{
    /// <summary>
    /// Busy-time feed (iCalendar) of a doctor across every clinic, without patient data. Protected by the doctor's
    /// token instead of the clinic key, so Google Calendar, Outlook or another clinic's system can subscribe to it.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("doctors/{id:int}/busy.ics")]
    [Produces("text/calendar")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBusyFeed(int id, [FromQuery] string? token, CancellationToken ct) =>
        await federation.GetBusyFeedAsync(id, token, ct) is { } ics
            ? File(System.Text.Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", $"medico-{id}-ocupado.ics")
            : NotFound();

    /// <summary>Imports an .ics calendar as external blocks of the doctor (re-importing a source replaces it).</summary>
    [Authorize(Policy = AuthPolicies.ManageAgenda)]
    [HttpPost("doctors/{id:int}/external-blocks/import")]
    [RequestSizeLimit(4_500_000)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ImportIcsResult>> Import(int id, ImportIcsRequest request, CancellationToken ct) =>
        ToActionResult(await federation.ImportAsync(CallerClinicId, id, request, ct));

    /// <summary>Replication tasks of the calling clinic (pending first).</summary>
    [Authorize(Policy = AuthPolicies.ManageAgenda)]
    [HttpGet("replication-tasks")]
    public async Task<ActionResult<List<ReplicationTaskDto>>> GetReplicationTasks([FromQuery] bool pendingOnly = false, CancellationToken ct = default) =>
        await federation.GetReplicationTasksAsync(CallerClinicId, pendingOnly, ct);

    /// <summary>Marks a replication task as done or pending.</summary>
    [Authorize(Policy = AuthPolicies.ManageAgenda)]
    [HttpPut("replication-tasks/{id:int}/done")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReplicationTaskDto>> SetDone(int id, SetReplicationDoneRequest request, CancellationToken ct) =>
        ToActionResult(await federation.SetReplicationDoneAsync(CallerClinicId, id, request.Done, ct));
}
