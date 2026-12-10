using AgendaClinic.Api.Security;
using AgendaClinic.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace AgendaClinic.Api.Controllers;

/// <summary>Base controller: exposes the calling clinic and maps command results to HTTP responses.</summary>
[ApiController]
[Produces("application/json")]
public abstract class ClinicControllerBase : ControllerBase
{
    /// <summary>Clinic the caller acts for (from the clinic key or the JWT <c>clinic_id</c> claim).</summary>
    protected int CallerClinicId => User.GetClinicId();

    /// <summary>
    /// Doctors may only read their own agenda: fills <paramref name="doctorId"/> with the caller's doctor when it is
    /// empty, and returns false when it names another doctor. Other roles pass through unchanged.
    /// </summary>
    protected bool TryScopeToCallerDoctor(ref int? doctorId)
    {
        if (User.FindRestrictedDoctorId() is not { } own)
        {
            return true;
        }

        if (doctorId is { } requested && requested != own)
        {
            return false;
        }

        doctorId = own;
        return true;
    }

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
