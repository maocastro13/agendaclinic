namespace AgendaClinic.Domain.Entities;

/// <summary>What a signed-in user may do.</summary>
public enum UserRole
{
    /// <summary>Every clinic: agenda, metrics and settings.</summary>
    Admin = 0,
    /// <summary>Front desk of one clinic: books, moves and cancels appointments.</summary>
    Reception = 1,
    /// <summary>A doctor: reads only their own agenda.</summary>
    Doctor = 2,
}

/// <summary>A person who signs in to the web client.</summary>
public class UserAccount
{
    /// <summary>Failed sign-ins in a row that lock the account.</summary>
    public const int MaxFailedSignIns = 5;

    /// <summary>How long a locked account stays locked.</summary>
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    /// <summary>Identifier.</summary>
    public int Id { get; set; }
    /// <summary>Sign-in e-mail, stored lower-case.</summary>
    public string Email { get; set; } = string.Empty;
    /// <summary>Name shown in the client.</summary>
    public string DisplayName { get; set; } = string.Empty;
    /// <summary>Salted password hash (ASP.NET Core Identity v3 format).</summary>
    public string PasswordHash { get; set; } = string.Empty;
    /// <summary>Role.</summary>
    public UserRole Role { get; set; }
    /// <summary>Home clinic: the clinic a reception user works for, and the default clinic of admins and doctors.</summary>
    public int ClinicId { get; set; }
    /// <summary>The doctor this account belongs to (role <see cref="UserRole.Doctor"/> only).</summary>
    public int? DoctorId { get; set; }
    /// <summary>Disabled accounts cannot sign in.</summary>
    public bool IsActive { get; set; } = true;
    /// <summary>Failed sign-ins since the last success.</summary>
    public int FailedSignInCount { get; set; }
    /// <summary>End of the current lockout (UTC), if any.</summary>
    public DateTime? LockoutEndUtc { get; set; }
    /// <summary>Last successful sign-in (UTC).</summary>
    public DateTime? LastSignInUtc { get; set; }

    /// <summary>Whether the account is locked at <paramref name="utcNow"/>.</summary>
    public bool IsLockedOut(DateTime utcNow) => LockoutEndUtc is { } end && end > utcNow;

    /// <summary>Counts a failed sign-in and locks the account after <see cref="MaxFailedSignIns"/> in a row.</summary>
    public void RegisterFailedSignIn(DateTime utcNow)
    {
        FailedSignInCount++;
        if (FailedSignInCount >= MaxFailedSignIns)
        {
            LockoutEndUtc = utcNow + LockoutDuration;
            FailedSignInCount = 0;
        }
    }

    /// <summary>Clears the failure counter and records the sign-in.</summary>
    public void RegisterSuccessfulSignIn(DateTime utcNow)
    {
        FailedSignInCount = 0;
        LockoutEndUtc = null;
        LastSignInUtc = utcNow;
    }
}
