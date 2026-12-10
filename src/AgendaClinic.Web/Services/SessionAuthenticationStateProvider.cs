using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace AgendaClinic.Web.Services;

/// <summary>
/// Builds the Blazor authentication state from <see cref="SessionState"/>. The user and role come from the sign-in
/// response; the API still validates the token on every request, so the client never decides access on its own.
/// </summary>
public sealed class SessionAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private readonly SessionState _session;

    /// <summary>Creates the provider and follows session changes.</summary>
    public SessionAuthenticationStateProvider(SessionState session)
    {
        _session = session;
        _session.Changed += OnChanged;
    }

    /// <inheritdoc />
    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        await _session.LoadAsync();
        var user = _session.User;
        if (user is null)
        {
            return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
        }

        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString(CultureInfo.InvariantCulture)),
            new("name", user.DisplayName),
            new("role", user.Role),
            new("clinic_id", user.ClinicId.ToString(CultureInfo.InvariantCulture)),
        };
        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "jwt", "name", "role")));
    }

    /// <inheritdoc />
    public void Dispose() => _session.Changed -= OnChanged;

    private void OnChanged() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
}
