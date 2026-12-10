using AgendaClinic.Application.Abstractions;
using AgendaClinic.Contracts;
using AgendaClinic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AgendaClinic.Application.Services;

/// <summary>Outcome of a sign-in or a clinic switch.</summary>
public enum AuthStatus
{
    /// <summary>Signed in; <see cref="AuthResult.Session"/> is set.</summary>
    Success,
    /// <summary>Unknown e-mail, wrong password or disabled account (never told apart, to avoid user enumeration).</summary>
    InvalidCredentials,
    /// <summary>Too many failed attempts; try again later.</summary>
    LockedOut,
    /// <summary>The user may not act for the requested clinic.</summary>
    ClinicNotAllowed,
}

/// <summary>Result of <see cref="AuthService"/>.</summary>
/// <param name="Status">Outcome.</param>
/// <param name="Session">Token and user when <paramref name="Status"/> is <see cref="AuthStatus.Success"/>.</param>
public sealed record AuthResult(AuthStatus Status, AuthSessionDto? Session = null);

/// <summary>Sign-in with e-mail and password, clinic switching and the current user.</summary>
public sealed class AuthService(
    IAgendaDbContext db,
    IPasswordHasher hasher,
    IAccessTokenIssuer tokens,
    TimeProvider time)
{
    /// <summary>Checks the credentials and issues a token for the requested (or home) clinic.</summary>
    public async Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = Normalize(request.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        var utcNow = time.GetUtcNow().UtcDateTime;
        if (user is null || !user.IsActive)
        {
            // Spend the same hashing time as a real check, so response time does not reveal which e-mails exist.
            _ = hasher.Hash(request.Password ?? string.Empty);
            return new AuthResult(AuthStatus.InvalidCredentials);
        }

        if (user.IsLockedOut(utcNow))
        {
            return new AuthResult(AuthStatus.LockedOut);
        }

        if (!hasher.Verify(user.PasswordHash, request.Password))
        {
            user.RegisterFailedSignIn(utcNow);
            await db.SaveChangesAsync(ct);
            return new AuthResult(user.IsLockedOut(utcNow) ? AuthStatus.LockedOut : AuthStatus.InvalidCredentials);
        }

        var allowed = await AllowedClinicIdsAsync(user, ct);
        var clinicId = request.ClinicId ?? user.ClinicId;
        if (!allowed.Contains(clinicId))
        {
            return new AuthResult(AuthStatus.ClinicNotAllowed);
        }

        user.RegisterSuccessfulSignIn(utcNow);
        await db.SaveChangesAsync(ct);
        return new AuthResult(AuthStatus.Success, await CreateSessionAsync(user, clinicId, allowed, ct));
    }

    /// <summary>Issues a new token for the same user acting for another clinic.</summary>
    public async Task<AuthResult> SwitchClinicAsync(int userId, int clinicId, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, ct);
        if (user is null)
        {
            return new AuthResult(AuthStatus.InvalidCredentials);
        }

        var allowed = await AllowedClinicIdsAsync(user, ct);
        return allowed.Contains(clinicId)
            ? new AuthResult(AuthStatus.Success, await CreateSessionAsync(user, clinicId, allowed, ct))
            : new AuthResult(AuthStatus.ClinicNotAllowed);
    }

    /// <summary>The signed-in user acting for <paramref name="clinicId"/>, or null when the account no longer exists.</summary>
    public async Task<CurrentUserDto?> GetCurrentUserAsync(int userId, int clinicId, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, ct);
        return user is null ? null : await ToDtoAsync(user, clinicId, await AllowedClinicIdsAsync(user, ct), ct);
    }

    /// <summary>Lower-cases and trims an e-mail the way it is stored.</summary>
    public static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>Clinics the user may act for: every clinic for admins, the clinics where a doctor works, the home clinic otherwise.</summary>
    private async Task<List<int>> AllowedClinicIdsAsync(UserAccount user, CancellationToken ct) => user.Role switch
    {
        UserRole.Admin => await db.Clinics.OrderBy(c => c.Id).Select(c => c.Id).ToListAsync(ct),
        UserRole.Doctor when user.DoctorId is { } doctorId => await db.DoctorClinicSchedules
            .Where(s => s.DoctorId == doctorId).Select(s => s.ClinicId).Distinct().OrderBy(id => id).ToListAsync(ct),
        _ => [user.ClinicId],
    };

    private async Task<AuthSessionDto> CreateSessionAsync(UserAccount user, int clinicId, List<int> allowed, CancellationToken ct)
    {
        var token = tokens.Issue(user, clinicId);
        return new AuthSessionDto
        {
            AccessToken = token.Value,
            ExpiresAt = token.ExpiresAt,
            User = await ToDtoAsync(user, clinicId, allowed, ct),
        };
    }

    private async Task<CurrentUserDto> ToDtoAsync(UserAccount user, int clinicId, List<int> allowed, CancellationToken ct) => new()
    {
        Id = user.Id,
        Email = user.Email,
        DisplayName = user.DisplayName,
        Role = RoleName(user.Role),
        ClinicId = clinicId,
        ClinicName = await db.Clinics.Where(c => c.Id == clinicId).Select(c => c.Name).FirstOrDefaultAsync(ct) ?? string.Empty,
        DoctorId = user.DoctorId,
        AllowedClinicIds = allowed,
    };

    /// <summary>Role name used in tokens and DTOs.</summary>
    public static string RoleName(UserRole role) => role switch
    {
        UserRole.Admin => AuthRoles.Admin,
        UserRole.Doctor => AuthRoles.Doctor,
        _ => AuthRoles.Reception,
    };
}
