using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgendaClinic.Contracts;
using Microsoft.AspNetCore.Components;

namespace AgendaClinic.Web.Services;

/// <summary>JSON settings shared with the API (web defaults + enums as strings).</summary>
public static class ApiJson
{
    /// <summary>Serializer options.</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>An API call that did not succeed, with a Spanish message ready to show.</summary>
public sealed class ApiException(HttpStatusCode status, string message, ScheduleConflictResponse? conflict = null) : Exception(message)
{
    /// <summary>HTTP status.</summary>
    public HttpStatusCode Status { get; } = status;

    /// <summary>Scheduling conflict when <see cref="Status"/> is 409.</summary>
    public ScheduleConflictResponse? Conflict { get; } = conflict;
}

/// <summary>Adds the access token to every request and signs out when the API rejects it.</summary>
public sealed class AccessTokenHandler(SessionState session, NavigationManager navigation) : DelegatingHandler
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (session.IsSignedIn)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Current!.AccessToken);
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized && request.Headers.Authorization is not null)
        {
            await session.SignOutAsync();
            navigation.NavigateTo("login?expired=true");
        }

        return response;
    }
}

/// <summary>Typed client of the AgendaClinic REST API.</summary>
public sealed class ApiClient(HttpClient http)
{
    /// <summary>Signs in.</summary>
    public Task<AuthSessionDto> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
        SendAsync<AuthSessionDto>(HttpMethod.Post, "api/auth/login", request, ct);

    /// <summary>Gets a token for another clinic.</summary>
    public Task<AuthSessionDto> SwitchClinicAsync(int clinicId, CancellationToken ct = default) =>
        SendAsync<AuthSessionDto>(HttpMethod.Post, "api/auth/switch-clinic", new SwitchClinicRequest { ClinicId = clinicId }, ct);

    /// <summary>Clinics of the network (the caller's is marked as current).</summary>
    public Task<List<ClinicDto>> GetClinicsAsync(CancellationToken ct = default) =>
        SendAsync<List<ClinicDto>>(HttpMethod.Get, "api/clinics", null, ct);

    /// <summary>Doctors who work at <paramref name="clinicId"/>.</summary>
    public Task<List<DoctorDto>> GetDoctorsAsync(int clinicId, CancellationToken ct = default) =>
        SendAsync<List<DoctorDto>>(HttpMethod.Get, $"api/doctors?clinicId={Int(clinicId)}", null, ct);

    /// <summary>Procedure catalog.</summary>
    public Task<List<ProcedureDto>> GetProceduresAsync(CancellationToken ct = default) =>
        SendAsync<List<ProcedureDto>>(HttpMethod.Get, "api/procedures", null, ct);

    /// <summary>Searches the clinic's patients by name or document.</summary>
    public Task<List<PatientDto>> SearchPatientsAsync(string? search, CancellationToken ct = default) =>
        SendAsync<List<PatientDto>>(HttpMethod.Get, "api/patients?search=" + Uri.EscapeDataString(search ?? string.Empty), null, ct);

    /// <summary>Registers a patient.</summary>
    public Task<PatientDto> CreatePatientAsync(CreatePatientRequest request, CancellationToken ct = default) =>
        SendAsync<PatientDto>(HttpMethod.Post, "api/patients", request, ct);

    /// <summary>Agenda of a doctor on a day.</summary>
    public Task<AgendaDto> GetAgendaAsync(DateTime date, int? doctorId, bool includeBusy, CancellationToken ct = default) =>
        SendAsync<AgendaDto>(HttpMethod.Get,
            $"api/appointments?date={Day(date)}&includeBusy={(includeBusy ? "true" : "false")}" + (doctorId is { } id ? $"&doctorId={Int(id)}" : string.Empty),
            null, ct);

    /// <summary>Days of a month with appointments.</summary>
    public Task<List<DateTime>> GetDaysWithAppointmentsAsync(int year, int month, int? doctorId, CancellationToken ct = default) =>
        SendAsync<List<DateTime>>(HttpMethod.Get,
            $"api/appointments/days?year={Int(year)}&month={Int(month)}" + (doctorId is { } id ? $"&doctorId={Int(id)}" : string.Empty),
            null, ct);

    /// <summary>Books an appointment; throws <see cref="ApiException"/> with <see cref="ApiException.Conflict"/> on 409.</summary>
    public Task<AppointmentDto> CreateAppointmentAsync(CreateAppointmentRequest request, CancellationToken ct = default) =>
        SendAsync<AppointmentDto>(HttpMethod.Post, "api/appointments", request, ct);

    /// <summary>Moves or edits an appointment.</summary>
    public Task<AppointmentDto> UpdateAppointmentAsync(int id, UpdateAppointmentRequest request, CancellationToken ct = default) =>
        SendAsync<AppointmentDto>(HttpMethod.Put, $"api/appointments/{Int(id)}", request, ct);

    /// <summary>Cancels an appointment.</summary>
    public Task<AppointmentDto> CancelAppointmentAsync(int id, CancellationToken ct = default) =>
        SendAsync<AppointmentDto>(HttpMethod.Delete, $"api/appointments/{Int(id)}", null, ct);

    /// <summary>Free start times of a doctor for a procedure on a day.</summary>
    public Task<AvailabilityDto> GetAvailabilityAsync(int doctorId, DateTime date, int procedureId, CancellationToken ct = default) =>
        SendAsync<AvailabilityDto>(HttpMethod.Get, $"api/doctors/{Int(doctorId)}/availability?date={Day(date)}&procedureId={Int(procedureId)}", null, ct);

    /// <summary>Manual replication queue.</summary>
    public Task<List<ReplicationTaskDto>> GetReplicationTasksAsync(bool pendingOnly, CancellationToken ct = default) =>
        SendAsync<List<ReplicationTaskDto>>(HttpMethod.Get, $"api/replication-tasks?pendingOnly={(pendingOnly ? "true" : "false")}", null, ct);

    /// <summary>Marks a replication task as done or pending.</summary>
    public Task<ReplicationTaskDto> SetReplicationDoneAsync(int id, bool done, CancellationToken ct = default) =>
        SendAsync<ReplicationTaskDto>(HttpMethod.Put, $"api/replication-tasks/{Int(id)}/done", new SetReplicationDoneRequest { Done = done }, ct);

    /// <summary>Imports an .ics calendar as external blocks of a doctor.</summary>
    public Task<ImportIcsResult> ImportIcsAsync(int doctorId, ImportIcsRequest request, CancellationToken ct = default) =>
        SendAsync<ImportIcsResult>(HttpMethod.Post, $"api/doctors/{Int(doctorId)}/external-blocks/import", request, ct);

    /// <summary>Whether the server and its database answer (<c>/health/ready</c>). False while Azure SQL resumes from pause.</summary>
    public async Task<bool> IsReadyAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await http.GetAsync(new Uri("health/ready", UriKind.Relative), ct);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    /// <summary>Dashboard metrics; <paramref name="clinicId"/> null means every clinic (admins only).</summary>
    public Task<MetricsDto> GetMetricsAsync(DateTime from, DateTime to, int? clinicId, CancellationToken ct = default) =>
        SendAsync<MetricsDto>(HttpMethod.Get,
            $"api/metrics?from={Day(from)}&to={Day(to)}" + (clinicId is { } id ? $"&clinicId={Int(id)}" : string.Empty),
            null, ct);

    /// <summary>Latest reminders of the current clinic.</summary>
    public Task<List<ReminderDto>> GetRemindersAsync(CancellationToken ct = default) =>
        SendAsync<List<ReminderDto>>(HttpMethod.Get, "api/reminders", null, ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: ApiJson.Options);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (HttpRequestException)
        {
            throw new ApiException(HttpStatusCode.ServiceUnavailable, "No se pudo conectar con el servidor. Revise su conexión e intente de nuevo.");
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                return (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options, ct))!;
            }

            throw await ToExceptionAsync(response, ct);
        }
    }

    private static async Task<ApiException> ToExceptionAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        if (response.StatusCode == HttpStatusCode.Conflict && TryRead<ScheduleConflictResponse>(text) is { } conflict)
        {
            return new ApiException(response.StatusCode, conflict.Message, conflict);
        }

        var lines = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in errors.EnumerateObject())
                {
                    lines.AddRange(field.Value.EnumerateArray().Select(m => m.GetString() ?? string.Empty));
                }
            }

            if (lines.Count == 0 && root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
            {
                lines.Add(detail.GetString()!);
            }

            if (lines.Count == 0 && root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
            {
                lines.Add(title.GetString()!);
            }
        }
        catch (JsonException)
        {
            // Not a ProblemDetails body; fall back to the status below.
        }

        var message = lines.Count > 0 ? string.Join(" ", lines) : response.StatusCode switch
        {
            HttpStatusCode.Forbidden => "No tiene permiso para esta acción.",
            HttpStatusCode.NotFound => "No se encontró el recurso.",
            HttpStatusCode.TooManyRequests => "Demasiadas solicitudes. Espere un momento e intente de nuevo.",
            _ => $"El servidor respondió {(int)response.StatusCode}.",
        };
        return new ApiException(response.StatusCode, message);
    }

    private static T? TryRead<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, ApiJson.Options);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);
}
