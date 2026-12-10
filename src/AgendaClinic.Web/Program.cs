using AgendaClinic.Web;
using AgendaClinic.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MudBlazor;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SessionState>();
builder.Services.AddScoped<AuthenticationStateProvider, SessionAuthenticationStateProvider>();
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();

// The API hosts this client, so every call goes to the same origin (no CORS).
builder.Services.AddScoped(sp => new ApiClient(new HttpClient(
    new AccessTokenHandler(sp.GetRequiredService<SessionState>(), sp.GetRequiredService<NavigationManager>())
    {
        InnerHandler = new HttpClientHandler(),
    })
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
}));
builder.Services.AddScoped<AgendaRealtime>();

builder.Services.AddMudServices(o =>
{
    o.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
    o.SnackbarConfiguration.VisibleStateDuration = 4000;
});

await builder.Build().RunAsync();
