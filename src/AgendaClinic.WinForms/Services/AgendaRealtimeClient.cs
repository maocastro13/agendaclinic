using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace AgendaClinic.WinForms.Services
{
    /// <summary>State of the real-time (SignalR) connection.</summary>
    public enum RealtimeState
    {
        /// <summary>Not connected.</summary>
        Disconnected = 0,

        /// <summary>Connection lost; SignalR is trying to reconnect.</summary>
        Reconnecting = 1,

        /// <summary>Connected and receiving events.</summary>
        Connected = 2,
    }

    /// <summary>Wraps the SignalR hub connection. Events are raised on background threads.</summary>
    public sealed class AgendaRealtimeClient : IDisposable
    {
        private readonly HubConnection _connection;
        private int? _doctorId;
        private bool _disposed;

        /// <summary>Creates the client (it does not connect until <see cref="StartAsync"/>).</summary>
        /// <param name="baseUrl">API base URL.</param>
        /// <param name="clinicKey">Clinic key sent as header.</param>
        public AgendaRealtimeClient(string baseUrl, string clinicKey)
        {
            string url = baseUrl.TrimEnd('/') + AgendaHubContract.Route;
            _connection = new HubConnectionBuilder()
                .WithUrl(url, options => options.Headers[ApiConventions.ClinicKeyHeader] = clinicKey)
                .WithAutomaticReconnect()
                .AddJsonProtocol(options =>
                {
                    options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                })
                .Build();

            _connection.On<AgendaChangedEvent>(AgendaHubContract.AgendaChanged, OnAgendaChanged);
            _connection.Reconnecting += OnReconnecting;
            _connection.Reconnected += OnReconnected;
            _connection.Closed += OnClosed;
        }

        /// <summary>Raised when a doctor's agenda changes in any clinic.</summary>
        public event EventHandler<AgendaChangedEvent> AgendaChanged;

        /// <summary>Raised when the connection state changes.</summary>
        public event EventHandler<RealtimeState> ConnectionStateChanged;

        /// <summary>Current state.</summary>
        public RealtimeState State { get; private set; } = RealtimeState.Disconnected;

        /// <summary>Tries to connect. Never throws: returns false when the hub is unreachable.</summary>
        public async Task<bool> StartAsync()
        {
            if (_disposed || State != RealtimeState.Disconnected)
            {
                return State == RealtimeState.Connected;
            }

            try
            {
                await _connection.StartAsync().ConfigureAwait(false);
                SetState(RealtimeState.Connected);
                await ResubscribeAsync().ConfigureAwait(false);
                return true;
            }
            catch (Exception)
            {
                SetState(RealtimeState.Disconnected);
                return false;
            }
        }

        /// <summary>Disconnects from the hub.</summary>
        public async Task StopAsync()
        {
            try
            {
                await _connection.StopAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
            }

            SetState(RealtimeState.Disconnected);
        }

        /// <summary>Subscribes to a doctor's changes (replacing the previous subscription). Remembered across reconnections.</summary>
        /// <param name="doctorId">Doctor.</param>
        public async Task SubscribeDoctorAsync(int doctorId)
        {
            int? previous = _doctorId;
            _doctorId = doctorId;
            if (State != RealtimeState.Connected)
            {
                return;
            }

            try
            {
                if (previous.HasValue && previous.Value != doctorId)
                {
                    await _connection.InvokeAsync(AgendaHubContract.UnsubscribeDoctor, previous.Value).ConfigureAwait(false);
                }

                await _connection.InvokeAsync(AgendaHubContract.SubscribeDoctor, doctorId).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Stops receiving a doctor's changes.</summary>
        /// <param name="doctorId">Doctor.</param>
        public async Task UnsubscribeDoctorAsync(int doctorId)
        {
            if (_doctorId == doctorId)
            {
                _doctorId = null;
            }

            if (State != RealtimeState.Connected)
            {
                return;
            }

            try
            {
                await _connection.InvokeAsync(AgendaHubContract.UnsubscribeDoctor, doctorId).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Stops the connection and releases it.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            AgendaChanged = null;
            ConnectionStateChanged = null;
            _ = _connection.DisposeAsync().AsTask();
        }

        private async Task ResubscribeAsync()
        {
            if (_doctorId.HasValue)
            {
                try
                {
                    await _connection.InvokeAsync(AgendaHubContract.SubscribeDoctor, _doctorId.Value).ConfigureAwait(false);
                }
                catch (Exception)
                {
                }
            }
        }

        private void OnAgendaChanged(AgendaChangedEvent change)
        {
            EventHandler<AgendaChangedEvent> handler = AgendaChanged;
            if (handler != null)
            {
                handler(this, change);
            }
        }

        private Task OnReconnecting(Exception error)
        {
            SetState(RealtimeState.Reconnecting);
            return Task.CompletedTask;
        }

        private async Task OnReconnected(string connectionId)
        {
            SetState(RealtimeState.Connected);
            await ResubscribeAsync().ConfigureAwait(false);
        }

        private Task OnClosed(Exception error)
        {
            SetState(RealtimeState.Disconnected);
            return Task.CompletedTask;
        }

        private void SetState(RealtimeState state)
        {
            State = state;
            EventHandler<RealtimeState> handler = ConnectionStateChanged;
            if (handler != null)
            {
                handler(this, state);
            }
        }
    }
}
