using AgendaClinic.Api.Security;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace AgendaClinic.Api.Realtime;

/// <summary>
/// Real-time channel of agenda changes. Every connection joins its clinic's group and can subscribe to doctors.
/// Authentication uses the same <c>X-Clinic-Key</c> header as the REST API (fallback authorization policy).
/// Events carry no patient data, so any clinic may subscribe to any doctor of the network.
/// </summary>
public sealed class AgendaHub : Hub
{
    /// <summary>Group name of a clinic.</summary>
    public static string ClinicGroup(int clinicId) => $"clinic:{clinicId}";

    /// <summary>Group name of a doctor.</summary>
    public static string DoctorGroup(int doctorId) => $"doctor:{doctorId}";

    /// <inheritdoc />
    public override async Task OnConnectedAsync()
    {
        var clinicId = Context.User.FindClinicId();
        if (clinicId is not null)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, ClinicGroup(clinicId.Value));
        }

        await base.OnConnectedAsync();
    }

    /// <summary>Starts receiving the changes of a doctor's agenda.</summary>
    [HubMethodName(AgendaHubContract.SubscribeDoctor)]
    public Task SubscribeDoctor(int doctorId) => Groups.AddToGroupAsync(Context.ConnectionId, DoctorGroup(doctorId));

    /// <summary>Stops receiving the changes of a doctor's agenda.</summary>
    [HubMethodName(AgendaHubContract.UnsubscribeDoctor)]
    public Task UnsubscribeDoctor(int doctorId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, DoctorGroup(doctorId));
}
