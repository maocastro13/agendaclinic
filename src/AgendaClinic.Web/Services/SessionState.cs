using System.Text.Json;
using AgendaClinic.Contracts;
using Microsoft.JSInterop;

namespace AgendaClinic.Web.Services;

/// <summary>
/// The signed-in session (access token + user), kept in memory and in <c>sessionStorage</c> (per tab, so two tabs can sign in to different clinics) so a page reload
/// keeps the user signed in until the token expires.
/// </summary>
public sealed class SessionState(IJSRuntime js, TimeProvider time)
{
    private const string StorageKey = "agendaclinic.session";
    private bool _loaded;

    /// <summary>Raised after sign-in, clinic switch and sign-out.</summary>
    public event Action? Changed;

    /// <summary>Current session, or null when signed out or expired.</summary>
    public AuthSessionDto? Current { get; private set; }

    /// <summary>Whether a non-expired session exists.</summary>
    public bool IsSignedIn => Current is not null && Current.ExpiresAt > time.GetUtcNow();

    /// <summary>The signed-in user, or null.</summary>
    public CurrentUserDto? User => IsSignedIn ? Current!.User : null;

    /// <summary>Whether the user may book, move and cancel (Admin and Reception).</summary>
    public bool CanManageAgenda => User?.Role is AuthRoles.Admin or AuthRoles.Reception;

    /// <summary>Whether the user is an admin.</summary>
    public bool IsAdmin => User?.Role == AuthRoles.Admin;

    /// <summary>Reads the stored session once per app start.</summary>
    public async Task LoadAsync()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        try
        {
            var json = await js.InvokeAsync<string?>("sessionStorage.getItem", StorageKey);
            Current = string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<AuthSessionDto>(json, ApiJson.Options);
        }
        catch (JsonException)
        {
            Current = null;
        }

        if (Current is not null && !IsSignedIn)
        {
            await SignOutAsync();
        }
    }

    /// <summary>Stores a new session (sign-in or clinic switch).</summary>
    public async Task SetAsync(AuthSessionDto session)
    {
        Current = session;
        _loaded = true;
        await js.InvokeVoidAsync("sessionStorage.setItem", StorageKey, JsonSerializer.Serialize(session, ApiJson.Options));
        Changed?.Invoke();
    }

    /// <summary>Forgets the session.</summary>
    public async Task SignOutAsync()
    {
        Current = null;
        await js.InvokeVoidAsync("sessionStorage.removeItem", StorageKey);
        Changed?.Invoke();
    }
}
