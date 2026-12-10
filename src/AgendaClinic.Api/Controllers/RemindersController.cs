using AgendaClinic.Api.Security;
using AgendaClinic.Application.Services;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Controllers;

/// <summary>Outbox of the reminders sent for the calling clinic's appointments.</summary>
[Route("api/reminders")]
[Authorize(Policy = AuthPolicies.ManageAgenda)]
public sealed class RemindersController(ReminderDispatcher reminders) : ClinicControllerBase
{
    /// <summary>Latest reminders, newest first.</summary>
    [HttpGet]
    public async Task<ActionResult<List<ReminderDto>>> Get([FromQuery] int take = 100, CancellationToken ct = default) =>
        await reminders.GetOutboxAsync(CallerClinicId, take, ct);
}
