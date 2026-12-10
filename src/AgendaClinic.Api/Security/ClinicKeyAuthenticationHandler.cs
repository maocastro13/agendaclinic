using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using AgendaClinic.Application.Abstractions;
using AgendaClinic.Application.Security;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AgendaClinic.Api.Security;

/// <summary>
/// Authenticates the calling clinic from the <c>X-Clinic-Key</c> header. Only the SHA-256 hash of the key is stored;
/// valid keys are cached for five minutes.
/// </summary>
public sealed class ClinicKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IAgendaDbContext db,
    IMemoryCache cache)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Authentication scheme name.</summary>
    public const string SchemeName = "ClinicKey";

    /// <summary>Claim that carries the clinic id.</summary>
    public const string ClinicIdClaim = AgendaClaims.ClinicId;

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiConventions.ClinicKeyHeader, out var values) || string.IsNullOrWhiteSpace(values))
        {
            return AuthenticateResult.NoResult();
        }

        var hash = ApiKeyHasher.Hash(values.ToString().Trim());
        var cacheKey = $"clinic-key:{hash}";

        if (!cache.TryGetValue(cacheKey, out (int Id, string Name) clinic))
        {
            var found = await db.Clinics.AsNoTracking()
                .Where(c => c.ApiKeyHash == hash)
                .Select(c => new { c.Id, c.Name })
                .FirstOrDefaultAsync(Context.RequestAborted);
            if (found is null)
            {
                return AuthenticateResult.Fail("Clave de clínica inválida.");
            }

            clinic = (found.Id, found.Name);
            cache.Set(cacheKey, clinic, TimeSpan.FromMinutes(5));
        }

        // A clinic key acts as the front desk of that clinic.
        var identity = new ClaimsIdentity(
            [
                new Claim(AgendaClaims.ClinicId, clinic.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim(AgendaClaims.Name, clinic.Name),
                new Claim(AgendaClaims.Role, AuthRoles.Reception),
            ],
            SchemeName,
            AgendaClaims.Name,
            AgendaClaims.Role);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
