using AgendaClinic.Domain.Entities;

namespace AgendaClinic.Application.Abstractions;

/// <summary>Hashes and verifies passwords. Implemented in Infrastructure with the ASP.NET Core Identity hasher.</summary>
public interface IPasswordHasher
{
    /// <summary>Returns a salted hash of <paramref name="password"/>.</summary>
    string Hash(string password);

    /// <summary>Checks <paramref name="password"/> against <paramref name="hash"/>.</summary>
    bool Verify(string hash, string password);
}

/// <summary>Issues signed access tokens. Implemented in the API, which owns the signing key.</summary>
public interface IAccessTokenIssuer
{
    /// <summary>Creates a token for <paramref name="user"/> acting for <paramref name="clinicId"/>.</summary>
    AccessToken Issue(UserAccount user, int clinicId);
}

/// <summary>A signed access token and its expiry.</summary>
/// <param name="Value">Serialized token.</param>
/// <param name="ExpiresAt">Expiry.</param>
public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);
