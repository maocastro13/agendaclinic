using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgendaClinic.Contracts;
using AgendaClinic.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace AgendaClinic.Api.IntegrationTests;

/// <summary>
/// Hosts the real API against a throw-away SQL Server LocalDB database (migrated + catalog seed, no demo appointments).
/// "Now" is fixed at Tuesday 2026-12-01 08:00 in Bogotá.
/// </summary>
public sealed class AgendaApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateTimeOffset FixedUtcNow = new(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _databaseName = $"AgendaClinic_Tests_{Guid.NewGuid():N}";

    public FakeTimeProvider Clock { get; } = new(FixedUtcNow);

    /// <summary>
    /// Environment variable with a SQL Server connection string (without database) to run the tests against,
    /// e.g. a Linux container in CI. When unset, SQL Server LocalDB is used.
    /// </summary>
    public const string SqlServerVariable = "AGENDACLINIC_TEST_SQLSERVER";

    private const string LocalDb = "Server=(localdb)\\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var server = Environment.GetEnvironmentVariable(SqlServerVariable);
        var connection = new SqlConnectionStringBuilder(string.IsNullOrWhiteSpace(server) ? LocalDb : server)
        {
            InitialCatalog = _databaseName,
        };

        builder.UseEnvironment("Testing");
        // Serve the Blazor client from its build output, as Development does by default.
        builder.UseStaticWebAssets();
        builder.UseSetting("ConnectionStrings:AgendaClinic", connection.ConnectionString);
        builder.UseSetting("Api:EnableSwagger", "true");
        builder.UseSetting("Http:RequireHttps", "false");
        builder.UseSetting("RateLimiting:Enabled", "false");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
        builder.UseSetting("Database:SeedDemoUsers", "true");
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Database:SeedDemoData", "false");
        builder.UseSetting("Reminders:Enabled", "false");
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }

    /// <summary>HTTP client authenticated as the clinic that owns <paramref name="clinicKey"/>.</summary>
    public HttpClient ClientFor(string clinicKey)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(ApiConventions.ClinicKeyHeader, clinicKey);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    /// <summary>HTTP client that sends <paramref name="accessToken"/> as a bearer token.</summary>
    public HttpClient ClientWithToken(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    /// <summary>Signs in a demo user and returns the session; fails the test when sign-in does not succeed.</summary>
    public async Task<AuthSessionDto> LoginAsync(string email, int? clinicId = null)
    {
        var response = await CreateClient().PostJsonAsync("/api/auth/login",
            new LoginRequest { Email = email, Password = DemoUsers.Password, ClinicId = clinicId });
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<AuthSessionDto>();
    }

    /// <summary>Runs a query directly against the test database.</summary>
    public async Task<T> QueryDbAsync<T>(Func<AgendaDbContext, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AgendaDbContext>());
    }

    public Task InitializeAsync()
    {
        _ = Server; // Starts the host: migrations and seed run here.
        return Task.CompletedTask;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await QueryDbAsync(db => db.Database.EnsureDeletedAsync());
        await base.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<AgendaApiFactory>
{
    public const string Name = "api";
}

internal static class HttpExtensions
{
    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsJsonAsync(url, body, AgendaApiFactory.Json);

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsJsonAsync(url, body, AgendaApiFactory.Json);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(AgendaApiFactory.Json))!;

    public static Task<T?> GetJsonAsync<T>(this HttpClient client, string url) =>
        client.GetFromJsonAsync<T>(url, AgendaApiFactory.Json);
}
