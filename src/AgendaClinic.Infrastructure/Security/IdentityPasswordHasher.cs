using AgendaClinic.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using AppPasswordHasher = AgendaClinic.Application.Abstractions.IPasswordHasher;

namespace AgendaClinic.Infrastructure.Security;

/// <summary>
/// Password hashing with the ASP.NET Core Identity v3 format (PBKDF2-HMAC-SHA512, random salt, 100 000 iterations),
/// without the rest of the Identity stack.
/// </summary>
public sealed class IdentityPasswordHasher : AppPasswordHasher
{
    private readonly PasswordHasher<UserAccount> _hasher = new();

    /// <inheritdoc />
    public string Hash(string password) => _hasher.HashPassword(null!, password);

    /// <inheritdoc />
    public bool Verify(string hash, string password) =>
        !string.IsNullOrEmpty(hash)
        && _hasher.VerifyHashedPassword(null!, hash, password) is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
}
