using AgendaClinic.Application.Abstractions;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AgendaClinic.Api.Security;

/// <summary>
/// Two ways in, one set of claims: users of the web client send a JWT (<c>Authorization: Bearer</c>, or
/// <c>access_token</c> on the SignalR hub), and integrations such as the WinForms client keep sending the clinic
/// API key (<c>X-Clinic-Key</c>), which acts as the Reception role of that clinic.
/// </summary>
public static class AuthenticationSetup
{
    /// <summary>Policy scheme that forwards to JWT or the clinic key.</summary>
    public const string SmartScheme = "JwtOrClinicKey";

    /// <summary>Registers both schemes, the selector, the token issuer and the role policies.</summary>
    public static IServiceCollection AddAgendaAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtSettings>()
            .Bind(configuration.GetSection(JwtSettings.SectionName))
            .Validate(s => s.SigningKey.Length >= 32, "Jwt:SigningKey must be at least 32 characters.")
            .ValidateOnStart();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();

        services
            .AddAuthentication(SmartScheme)
            .AddPolicyScheme(SmartScheme, "JWT or clinic key", o => o.ForwardDefaultSelector = SelectScheme)
            .AddJwtBearer()
            .AddScheme<AuthenticationSchemeOptions, ClinicKeyAuthenticationHandler>(ClinicKeyAuthenticationHandler.SchemeName, null);
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearer>();

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(AuthPolicies.ManageAgenda, p => p.RequireRole(AuthRoles.Admin, AuthRoles.Reception))
            .AddPolicy(AuthPolicies.AdminOnly, p => p.RequireRole(AuthRoles.Admin));
        return services;
    }

    private static string SelectScheme(HttpContext context)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        return context.Request.Path.StartsWithSegments(AgendaHubContract.Route) && context.Request.Query.ContainsKey("access_token")
            ? JwtBearerDefaults.AuthenticationScheme
            : ClinicKeyAuthenticationHandler.SchemeName;
    }

    /// <summary>Configures token validation from <see cref="JwtSettings"/> and the injected <see cref="TimeProvider"/>.</summary>
    private sealed class ConfigureJwtBearer(IOptions<JwtSettings> settings, TimeProvider time) : IConfigureNamedOptions<JwtBearerOptions>
    {
        public void Configure(string? name, JwtBearerOptions options)
        {
            if (name != JwtBearerDefaults.AuthenticationScheme)
            {
                return;
            }

            var jwt = settings.Value;
            options.MapInboundClaims = false;
            options.TimeProvider = time;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = jwt.Issuer,
                ValidAudience = jwt.Audience,
                IssuerSigningKey = jwt.GetSecurityKey(),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                NameClaimType = AgendaClaims.Name,
                RoleClaimType = AgendaClaims.Role,
                ClockSkew = TimeSpan.FromSeconds(30),
                // Lifetime is checked against the app's TimeProvider (a fake clock in tests), not DateTime.UtcNow.
                LifetimeValidator = (notBefore, expires, _, _) =>
                {
                    var now = time.GetUtcNow().UtcDateTime;
                    return (notBefore is null || notBefore.Value <= now.AddSeconds(30))
                        && expires is not null && expires.Value > now.AddSeconds(-30);
                },
            };
            options.Events = new JwtBearerEvents
            {
                // Browsers cannot set headers on WebSocket requests, so the hub receives the token in the query string.
                OnMessageReceived = context =>
                {
                    var token = context.Request.Query["access_token"].ToString();
                    if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments(AgendaHubContract.Route))
                    {
                        context.Token = token;
                    }

                    return Task.CompletedTask;
                },
            };
        }

        public void Configure(JwtBearerOptions options) => Configure(Options.DefaultName, options);
    }
}
