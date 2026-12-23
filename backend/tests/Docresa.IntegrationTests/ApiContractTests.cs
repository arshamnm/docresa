using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class ApiContractTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ApiContractTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task ApiResponseIsNoStoreAndPreservesSafeCorrelationId()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/capabilities");
        request.Headers.Add("X-Correlation-ID", "contract-test-123");

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("contract-test-123", response.Headers.GetValues("X-Correlation-ID").Single());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains(response.Headers.Pragma, value => value.Name == "no-cache");
    }

    [Fact]
    public async Task UnknownApiRouteReturnsCorrelatedProblemDetails()
    {
        using var response = await _client.GetAsync("/api/v1/does-not-exist");
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("not_found", problem?.Code);
        Assert.Equal(response.Headers.GetValues("X-Correlation-ID").Single(), problem?.TraceId);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DevelopmentOpenApiDescribesCapabilitiesEndpoint()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        var openApi = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, openApi);
        Assert.Contains("/api/v1/capabilities", openApi, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LiveProbeIsAvailableAndReadyProbeDoesNotExposeDependencyDetails()
    {
        using var live = await _client.GetAsync("/health/live");
        using var ready = await _client.GetAsync("/health/ready");
        var body = await ready.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Contains(ready.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable });
        using var document = JsonDocument.Parse(body);
        var fields = document.RootElement.EnumerateObject().ToArray();
        Assert.Single(fields);
        Assert.Equal("status", fields[0].Name);
        Assert.Equal(
            ready.StatusCode == HttpStatusCode.OK ? "healthy" : "unhealthy",
            document.RootElement.GetProperty("status").GetString());
        Assert.DoesNotContain("database", body, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record ProblemResponse(string? Code, string? TraceId);
}
