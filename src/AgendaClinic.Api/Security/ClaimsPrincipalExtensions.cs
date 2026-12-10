using System.Globalization;
using System.Security.Claims;

namespace AgendaClinic.Api.Security;

/// <summary>Reads the AgendaClinic claims from an authenticated principal.</summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>Returns the clinic the caller acts for, or null when the claim is missing or malformed.</summary>
    public static int? FindClinicId(this ClaimsPrincipal? principal) =>
        int.TryParse(principal?.FindFirst(ClinicKeyAuthenticationHandler.ClinicIdClaim)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;

    /// <summary>Returns the clinic the caller acts for; throws when an authenticated request lacks the claim.</summary>
    public static int GetClinicId(this ClaimsPrincipal principal) =>
        principal.FindClinicId() ?? throw new InvalidOperationException("The authenticated principal has no clinic claim.");
}
