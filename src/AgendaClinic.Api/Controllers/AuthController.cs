using AgendaClinic.Api.Security;
using AgendaClinic.Application.Services;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AgendaClinic.Api.Controllers;

/// <summary>Sign-in for the web client: e-mail and password in, JWT access token out.</summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    /// <summary>Signs in and returns an access token for the requested (or home) clinic.</summary>
    /// <response code="401">Wrong e-mail or password.</response>
    /// <response code="403">The user may not act for the requested clinic.</response>
    /// <response code="423">Too many failed attempts; the account is locked for a few minutes.</response>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.LoginPolicy)]
    [HttpPost("login")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status423Locked)]
    public async Task<ActionResult<AuthSessionDto>> Login(LoginRequest request, CancellationToken ct) =>
        ToActionResult(await auth.LoginAsync(request, ct));

    /// <summary>Returns a new token that acts for another clinic (admins: any clinic; doctors: clinics where they work).</summary>
    [HttpPost("switch-clinic")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AuthSessionDto>> SwitchClinic(SwitchClinicRequest request, CancellationToken ct) =>
        User.FindUserId() is { } userId
            ? ToActionResult(await auth.SwitchClinicAsync(userId, request.ClinicId, ct))
            : Problem(statusCode: StatusCodes.Status403Forbidden, title: "Solo los usuarios con sesión pueden cambiar de sede.");

    /// <summary>The signed-in user and the clinic the token acts for.</summary>
    [HttpGet("me")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CurrentUserDto>> Me(CancellationToken ct)
    {
        if (User.FindUserId() is not { } userId)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Esta credencial es una clave de sede, no un usuario.");
        }

        return await auth.GetCurrentUserAsync(userId, User.GetClinicId(), ct) is { } user ? user : NotFound();
    }

    private ActionResult<AuthSessionDto> ToActionResult(AuthResult result) => result.Status switch
    {
        AuthStatus.Success => result.Session!,
        AuthStatus.LockedOut => Problem(
            statusCode: StatusCodes.Status423Locked,
            title: "Cuenta bloqueada temporalmente.",
            detail: "Hubo demasiados intentos fallidos. Intente de nuevo en unos minutos."),
        AuthStatus.ClinicNotAllowed => Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "No tiene acceso a esa sede."),
        _ => Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Correo o contraseña incorrectos."),
    };
}
