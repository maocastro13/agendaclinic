using System;
using System.Collections.Generic;

namespace AgendaClinic.Contracts
{
    /// <summary>Role names carried in the access token's <c>role</c> claim.</summary>
    public static class AuthRoles
    {
        /// <summary>Every clinic: agenda, metrics and settings.</summary>
        public const string Admin = "Admin";
        /// <summary>Front desk of one clinic.</summary>
        public const string Reception = "Reception";
        /// <summary>A doctor, read-only on their own agenda.</summary>
        public const string Doctor = "Doctor";
    }

    /// <summary>Sign-in with e-mail and password.</summary>
    public class LoginRequest
    {
        /// <summary>E-mail.</summary>
        public string Email { get; set; } = string.Empty;
        /// <summary>Password.</summary>
        public string Password { get; set; } = string.Empty;
        /// <summary>Clinic to act for (admins: any clinic; doctors: a clinic where they work). Defaults to the home clinic.</summary>
        public int? ClinicId { get; set; }
    }

    /// <summary>Asks for a new token that acts for another clinic.</summary>
    public class SwitchClinicRequest
    {
        /// <summary>Clinic to act for.</summary>
        public int ClinicId { get; set; }
    }

    /// <summary>The signed-in user, as the client shows it.</summary>
    public class CurrentUserDto
    {
        /// <summary>User id.</summary>
        public int Id { get; set; }
        /// <summary>E-mail.</summary>
        public string Email { get; set; } = string.Empty;
        /// <summary>Name shown in the client.</summary>
        public string DisplayName { get; set; } = string.Empty;
        /// <summary>One of <see cref="AuthRoles"/>.</summary>
        public string Role { get; set; } = string.Empty;
        /// <summary>Clinic the token acts for.</summary>
        public int ClinicId { get; set; }
        /// <summary>Name of that clinic.</summary>
        public string ClinicName { get; set; } = string.Empty;
        /// <summary>Doctor of the account (role Doctor only).</summary>
        public int? DoctorId { get; set; }
        /// <summary>Clinics the user may switch to.</summary>
        public List<int> AllowedClinicIds { get; set; } = new List<int>();
    }

    /// <summary>Access token and the user it belongs to.</summary>
    public class AuthSessionDto
    {
        /// <summary>JWT for the <c>Authorization: Bearer</c> header and the SignalR <c>access_token</c> query string.</summary>
        public string AccessToken { get; set; } = string.Empty;
        /// <summary>When the token expires.</summary>
        public DateTimeOffset ExpiresAt { get; set; }
        /// <summary>The signed-in user.</summary>
        public CurrentUserDto User { get; set; } = new CurrentUserDto();
    }
}
