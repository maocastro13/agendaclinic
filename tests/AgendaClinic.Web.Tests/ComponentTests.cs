using System.Net;
using System.Text;
using AgendaClinic.Contracts;
using AgendaClinic.Web.Components;
using AgendaClinic.Web.Pages;
using AgendaClinic.Web.Services;
using Bunit;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace AgendaClinic.Web.Tests;

public sealed class ComponentTests : BunitContext, IAsyncLifetime
{
    public ComponentTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(TimeProvider.System);
    }

    private static ScheduleConflictResponse Conflict(DateTime? next) => new()
    {
        Message = "El horario no está disponible.",
        NextAvailableStart = next,
        Violations =
        [
            new ViolationDto { Code = "Overlap", Message = "Se cruza con otra cita.", ConflictStart = new DateTime(2026, 12, 7, 9, 0, 0), ConflictEnd = new DateTime(2026, 12, 7, 10, 0, 0) },
            new ViolationDto { Code = "TravelTime", Message = "No alcanza el tiempo de traslado entre sedes." },
        ],
    };

    [Fact]
    public void ConflictPanel_ListsEveryViolation_AndOffersTheNextFreeStart()
    {
        var next = new DateTime(2026, 12, 7, 10, 15, 0);
        DateTime? chosen = null;

        var panel = Render<ConflictPanel>(p => p
            .Add(x => x.Conflict, Conflict(next))
            .Add(x => x.OnUseNext, (DateTime value) => chosen = value));

        panel.FindAll("[data-testid=violation]").Should().HaveCount(2);
        panel.Markup.Should().Contain("09:00–10:00");
        panel.Find("[data-testid=use-next]").Click();
        chosen.Should().Be(next);
    }

    [Fact]
    public void ConflictPanel_WithoutAFreeSlot_SuggestsAnotherDay()
    {
        var panel = Render<ConflictPanel>(p => p.Add(x => x.Conflict, Conflict(next: null)));

        panel.FindAll("[data-testid=use-next]").Should().BeEmpty();
        panel.Markup.Should().Contain("pruebe otra fecha");
    }

    [Fact]
    public void AgendaTimeline_MergesAppointmentsAndBusyBlocksByTime_AndHidesCancelled()
    {
        var agenda = new AgendaDto
        {
            Appointments =
            [
                new AppointmentDto { Id = 1, PatientName = "Ana Gómez", ProcedureName = "Consulta", Start = At(11), End = At(11, 30), OccupiedEnd = At(11, 40) },
                new AppointmentDto { Id = 2, PatientName = "Cancelada", Start = At(8), End = At(8, 30), Status = AppointmentStatus.Cancelled },
            ],
            BusyBlocks =
            [
                new BusyBlockDto { Start = At(9), End = At(10), Label = ApiConventions.OtherClinicBusyLabel, Kind = BusyBlockKind.OtherClinic },
            ],
        };

        var timeline = Render<AgendaTimeline>(p => p.Add(x => x.Agenda, agenda));

        timeline.FindAll("[data-testid=appointment]").Should().ContainSingle();
        var busy = timeline.Find("[data-testid=busy-block]");
        busy.TextContent.Should().Contain("Ocupado – otra sede");
        timeline.Markup.IndexOf("09:00", StringComparison.Ordinal).Should().BeLessThan(timeline.Markup.IndexOf("11:00", StringComparison.Ordinal));

        timeline.Render(p => p.Add(x => x.ShowCancelled, true));
        timeline.FindAll("[data-testid=appointment]").Should().HaveCount(2);
    }

    [Fact]
    public void AgendaTimeline_EmptyDay_SaysSo()
    {
        var timeline = Render<AgendaTimeline>(p => p.Add(x => x.Agenda, new AgendaDto()));

        timeline.Find("[data-testid=empty-day]").TextContent.Should().Contain("Sin citas");
    }

    [Fact]
    public void Login_WithWrongPassword_ShowsTheApiMessage_AndStaysSignedOut()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized, """{"title":"Correo o contraseña incorrectos.","status":401}""");
        Services.AddScoped<SessionState>();
        Services.AddScoped(sp => new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") }));
        Render<MudBlazor.MudPopoverProvider>();

        var page = Render<Login>();
        page.FindAll("button").First(b => b.TextContent.Contains("Recepción Chicó")).Click();

        page.WaitForAssertion(() => page.Markup.Should().Contain("Correo o contraseña incorrectos."));
        page.FindAll("[data-testid=waking-up]").Should().NotBeEmpty("/health/ready did not answer 200, so the database may be waking up");
        handler.LastBody.Should().Contain("recepcion.chico@agendaclinic.demo");
        Services.GetRequiredService<SessionState>().IsSignedIn.Should().BeFalse();
        Services.GetRequiredService<NavigationManager>().Uri.Should().Be("http://localhost/", "a failed sign-in does not navigate");
    }

    [Fact]
    public void Metrics_ShowsTheHeadlineFiguresAndTheOccupancyTable()
    {
        var metrics = new MetricsDto
        {
            Appointments = 12, Cancelled = 3, CancellationRate = 0.2, VirtualShare = 0.25, Occupancy = 0.4,
            OccupancyByDoctor = [new OccupancyDto { DoctorName = "Dra. Camila Torres", ClinicName = "Sede Usaquén", BookedMinutes = 540, ScheduledMinutes = 1080, Occupancy = 0.5 }],
            AppointmentsPerDay = [new DailyCountDto { Date = new DateTime(2026, 12, 1), Count = 12 }],
            TopProcedures = [new NamedCountDto { Name = "Consulta", Count = 7 }],
        };
        var handler = new StubHandler(HttpStatusCode.OK, System.Text.Json.JsonSerializer.Serialize(metrics, ApiJson.Options));
        Services.AddScoped<SessionState>();
        Services.AddScoped(sp => new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") }));
        Render<MudBlazor.MudPopoverProvider>();

        var page = Render<Metrics>();

        page.WaitForAssertion(() => page.Find("[data-testid=kpi-appointments]").TextContent.Should().Contain("12").And.Contain("3 canceladas"));
        page.Find("[data-testid=kpi-occupancy]").TextContent.Should().Contain("40");
        page.Markup.Should().Contain("Dra. Camila Torres").And.Contain("9 h").And.Contain("18 h");
        handler.LastUri!.PathAndQuery.Should().StartWith("/api/metrics?from=");
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    // MudBlazor services are async-disposable only; xUnit v2 must dispose the context asynchronously.
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    private static DateTime At(int hour, int minute = 0) => new(2026, 12, 7, hour, minute, 0);

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? LastBody { get; private set; }

        public Uri? LastUri { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/problem+json") };
        }
    }
}
