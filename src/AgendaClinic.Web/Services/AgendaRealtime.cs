using System.Text.Json.Serialization;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;

namespace AgendaClinic.Web.Services;

/// <summary>Connection state shown in the app bar.</summary>
public enum RealtimeStatus
{
    /// <summary>Not connected yet or signed out.</summary>
    Offline,
    /// <summary>Connecting or reconnecting.</summary>
    Connecting,
    /// <summary>Receiving changes live.</summary>
    Live,
}

/// <summary>
/// SignalR client of <c>/hubs/agenda</c>: follows one doctor and raises <see cref="AgendaChanged"/> when any clinic
/// books, moves or cancels in that doctor's agenda. Reconnects automatically and re-subscribes after a reconnect.
/// </summary>
public sealed class AgendaRealtime(SessionState session, NavigationManager navigation) : IAsyncDisposable
{
    private HubConnection? _connection;
    private string? _connectedToken;
    private int? _doctorId;

    /// <summary>A change in the followed doctor's agenda.</summary>
    public event Func<AgendaChangedEvent, Task>? AgendaChanged;

    /// <summary>Connection state changed.</summary>
    public event Action? StatusChanged;

    /// <summary>Current connection state.</summary>
    public RealtimeStatus Status { get; private set; } = RealtimeStatus.Offline;

    /// <summary>Follows <paramref name="doctorId"/> (and stops following the previous doctor).</summary>
    public async Task FollowDoctorAsync(int doctorId)
    {
        await EnsureConnectedAsync();
        if (_connection is not { State: HubConnectionState.Connected })
        {
            _doctorId = doctorId;
            return;
        }

        if (_doctorId is { } previous && previous != doctorId)
        {
            await _connection.InvokeAsync(AgendaHubContract.UnsubscribeDoctor, previous);
        }

        _doctorId = doctorId;
        await _connection.InvokeAsync(AgendaHubContract.SubscribeDoctor, doctorId);
    }

    /// <summary>Closes the connection (sign-out or clinic switch, so the next one uses the new token).</summary>
    public async Task DisconnectAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }

        _connectedToken = null;
        SetStatus(RealtimeStatus.Offline);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await DisconnectAsync();

    private async Task EnsureConnectedAsync()
    {
        var token = session.Current?.AccessToken;
        if (token is null)
        {
            return;
        }

        if (_connection is not null && _connectedToken == token)
        {
            return;
        }

        await DisconnectAsync();
        _connectedToken = token;
        _connection = new HubConnectionBuilder()
            .WithUrl(navigation.ToAbsoluteUri(AgendaHubContract.Route.TrimStart('/')), o => o.AccessTokenProvider = () => Task.FromResult(session.Current?.AccessToken))
            .WithAutomaticReconnect()
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();

        _connection.On<AgendaChangedEvent>(AgendaHubContract.AgendaChanged, async change =>
        {
            if (AgendaChanged is { } handler)
            {
                await handler(change);
            }
        });
        _connection.Reconnecting += _ =>
        {
            SetStatus(RealtimeStatus.Connecting);
            return Task.CompletedTask;
        };
        _connection.Reconnected += async _ =>
        {
            SetStatus(RealtimeStatus.Live);
            if (_doctorId is { } doctorId)
            {
                await _connection.InvokeAsync(AgendaHubContract.SubscribeDoctor, doctorId);
            }
        };
        _connection.Closed += _ =>
        {
            SetStatus(RealtimeStatus.Offline);
            return Task.CompletedTask;
        };

        SetStatus(RealtimeStatus.Connecting);
        try
        {
            await _connection.StartAsync();
            SetStatus(RealtimeStatus.Live);
        }
        catch (HttpRequestException)
        {
            // The page keeps working without live updates; the agenda can still be refreshed by hand.
            SetStatus(RealtimeStatus.Offline);
        }
    }

    private void SetStatus(RealtimeStatus status)
    {
        Status = status;
        StatusChanged?.Invoke();
    }
}
