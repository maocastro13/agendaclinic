namespace AgendaClinic.Api.Security;

/// <summary>Claim types shared by both authentication schemes (clinic API key and JWT).</summary>
public static class AgendaClaims
{
    /// <summary>User id (JWT <c>sub</c>). Absent for API-key callers.</summary>
    public const string UserId = "sub";

    /// <summary>Display name.</summary>
    public const string Name = "name";

    /// <summary>Role, one of <see cref="Contracts.AuthRoles"/>.</summary>
    public const string Role = "role";

    /// <summary>Clinic the caller acts for.</summary>
    public const string ClinicId = "clinic_id";

    /// <summary>Doctor of the account (role Doctor only).</summary>
    public const string DoctorId = "doctor_id";
}

/// <summary>Authorization policy names.</summary>
public static class AuthPolicies
{
    /// <summary>Book, move and cancel appointments, create patients and work the federation queue: Admin and Reception.</summary>
    public const string ManageAgenda = "ManageAgenda";

    /// <summary>Admin only.</summary>
    public const string AdminOnly = "AdminOnly";
}
