using System.Net;
using FluentAssertions;

namespace AgendaClinic.Api.IntegrationTests;

/// <summary>The API serves the Blazor client without letting its SPA fallback swallow server routes.</summary>
[Collection(ApiCollection.Name)]
public class WebClientHostingTests(AgendaApiFactory factory)
{
    [Theory]
    [InlineData("/")]
    [InlineData("/login")]
    [InlineData("/pacientes")]
    public async Task ClientRoutes_ServeTheBlazorHostPage_Anonymously(string path)
    {
        var response = await factory.CreateClient().GetAsync(new Uri(path, UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        (await response.Content.ReadAsStringAsync()).Should().Contain("_framework/blazor.webassembly");
    }

    [Theory]
    [InlineData("/api/does-not-exist")]
    [InlineData("/hubs/does-not-exist")]
    public async Task ServerPaths_NeverFallBackToTheClient(string path)
    {
        var response = await factory.CreateClient().GetAsync(new Uri(path, UriKind.Relative));

        response.Content.Headers.ContentType?.MediaType.Should().NotBe("text/html");
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.NotFound);
    }
}
