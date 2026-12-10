using System.Globalization;
using System.Security.Claims;
using System.Text;
using AgendaClinic.Application.Abstractions;
using AgendaClinic.Application.Services;
using AgendaClinic.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AgendaClinic.Api.Security;

/// <summary>JWT settings (section <c>Jwt</c>).</summary>
public sealed class JwtSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Jwt";

    /// <summary>Token issuer.</summary>
    public string Issuer { get; set; } = "AgendaClinic";

    /// <summary>Token audience.</summary>
    public string Audience { get; set; } = "AgendaClinic";

    /// <summary>HMAC-SHA256 signing key, at least 32 characters. Keep it out of source control outside Development.</summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Access token lifetime in minutes.</summary>
    public int AccessTokenMinutes { get; set; } = 60;

    /// <summary>The signing key as a security key; throws with a clear message when it is missing or too short.</summary>
    public SymmetricSecurityKey GetSecurityKey() =>
        SigningKey.Length >= 32
            ? new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey))
            : throw new InvalidOperationException(
                "Missing or too short 'Jwt:SigningKey' (at least 32 characters). Set it with user secrets, an environment variable (Jwt__SigningKey) or App Service settings.");
}

/// <summary>Issues HMAC-SHA256 signed JWT access tokens with the AgendaClinic claims.</summary>
public sealed class JwtAccessTokenIssuer(IOptions<JwtSettings> options, TimeProvider time) : IAccessTokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();

    /// <inheritdoc />
    public AccessToken Issue(UserAccount user, int clinicId)
    {
        var settings = options.Value;
        var now = time.GetUtcNow();
        var expires = now.AddMinutes(settings.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(AgendaClaims.UserId, user.Id.ToString(CultureInfo.InvariantCulture)),
            new(AgendaClaims.Name, user.DisplayName),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(AgendaClaims.Role, AuthService.RoleName(user.Role)),
            new(AgendaClaims.ClinicId, clinicId.ToString(CultureInfo.InvariantCulture)),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        if (user.DoctorId is { } doctorId)
        {
            claims.Add(new Claim(AgendaClaims.DoctorId, doctorId.ToString(CultureInfo.InvariantCulture)));
        }

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(settings.GetSecurityKey(), SecurityAlgorithms.HmacSha256),
        });
        return new AccessToken(token, expires);
    }
}
