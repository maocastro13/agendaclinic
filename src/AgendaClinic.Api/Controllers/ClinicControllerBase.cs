using System.Security.Claims;
using AgendaClinic.Api.Security;
using AgendaClinic.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Controllers;

/// <summary>Base controller: exposes the calling clinic and maps command results to HTTP responses.</summary>
[ApiController]
[Produces("application/json")]
public abstract class ClinicControllerBase : ControllerBase
{
    /// <summary>Clinic identified by the <c>X-Clinic-Key</c> header.</summary>
    protected int CallerClinicId => User.GetClinicId();

    /// <summary>Maps a command result: 200/201, 400 (validation problem), 404 or 409 (schedule conflict).</summary>
    protected ActionResult<T> ToActionResult<T>(CommandResult<T> result, Func<T, ActionResult<T>>? onSuccess = null)
    {
        switch (result.Status)
        {
            case ResultStatus.Success:
                return onSuccess is null ? Ok(result.Value) : onSuccess(result.Value!);
            case ResultStatus.NotFound:
                return NotFound();
            case ResultStatus.Conflict:
                return Conflict(result.Conflict);
            default:
                return ValidationProblem(new ValidationProblemDetails(result.Errors.ToDictionary(e => e.Key, e => e.Value))
                {
                    Title = "Los datos enviados no son válidos.",
                });
        }
    }
}
