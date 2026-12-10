using System.Globalization;
using System.Security.Claims;
using AgendaClinic.Contracts;

namespace AgendaClinic.Api.Security;

/// <summary>Reads the AgendaClinic claims from an authenticated principal.</summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>Returns the clinic the caller acts for, or null when the claim is missing or malformed.</summary>
    public static int? FindClinicId(this ClaimsPrincipal? principal) => FindInt(principal, AgendaClaims.ClinicId);

    /// <summary>Returns the clinic the caller acts for; throws when an authenticated request lacks the claim.</summary>
    public static int GetClinicId(this ClaimsPrincipal principal) =>
        principal.FindClinicId() ?? throw new InvalidOperationException("The authenticated principal has no clinic claim.");

    /// <summary>Returns the signed-in user's id, or null for API-key callers.</summary>
    public static int? FindUserId(this ClaimsPrincipal? principal) => FindInt(principal, AgendaClaims.UserId);

    /// <summary>
    /// Returns the doctor a Doctor-role caller is restricted to, or null when the caller is not a doctor
    /// (admins, reception and API-key callers see every doctor of their clinic).
    /// </summary>
    public static int? FindRestrictedDoctorId(this ClaimsPrincipal? principal) =>
        principal?.IsInRole(AuthRoles.Doctor) == true ? FindInt(principal, AgendaClaims.DoctorId) ?? 0 : null;

    private static int? FindInt(ClaimsPrincipal? principal, string claimType) =>
        int.TryParse(principal?.FindFirst(claimType)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;
}
