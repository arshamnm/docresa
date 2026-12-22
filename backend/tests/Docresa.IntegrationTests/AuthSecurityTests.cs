using System.Net;
using System.Net.Http.Json;
using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class AuthSecurityTests
{
    [Fact]
    public void Return_to_only_accepts_allowlisted_local_application_paths()
    {
        Assert.Equal("/workspace", ReturnToPath.Normalize(null));
        Assert.Equal("/workspace/documents", ReturnToPath.Normalize("/workspace/documents"));
        Assert.Equal("/editor/123", ReturnToPath.Normalize("/editor/123"));
        Assert.Equal("/workspace", ReturnToPath.Normalize("https://attacker.invalid"));
        Assert.Equal("/workspace", ReturnToPath.Normalize("//attacker.invalid/path"));
        Assert.Equal("/workspace", ReturnToPath.Normalize("/%2f%2fattacker.invalid"));
        Assert.Equal("/workspace", ReturnToPath.Normalize("/workspace/%2e%2e/auth"));
    }

    [Fact]
    public async Task Csrf_bootstrap_is_no_store_and_login_is_origin_checked_and_rate_limited()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var bootstrap = await client.GetAsync("/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, bootstrap.StatusCode);
        Assert.True(bootstrap.Headers.CacheControl?.NoStore);
        Assert.Contains(bootstrap.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("docresa-csrf-dev=", StringComparison.Ordinal));
        var csrf = await bootstrap.Content.ReadFromJsonAsync<CsrfBootstrapResponse>();
        Assert.NotNull(csrf);
        Assert.NotEmpty(csrf.RequestToken);

        using var wrongOrigin = new HttpRequestMessage(HttpMethod.Post, "/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest("unknown@example.test", "not-a-password", "/workspace"))
        };
        wrongOrigin.Headers.Add("Origin", "https://attacker.invalid");
        wrongOrigin.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
        using var denied = await client.SendAsync(wrongOrigin);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        for (var attempt = 0; attempt < 20; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/auth/login")
            {
                Content = JsonContent.Create(new LoginRequest($"missing-{attempt}@example.test", "not-a-password", "/workspace"))
            };
            request.Headers.Add("Origin", "https://docresa.example");
            request.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            using var response = await client.SendAsync(request);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limitedRequest = new HttpRequestMessage(HttpMethod.Post, "/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest("missing-21@example.test", "not-a-password", "/workspace"))
        };
        limitedRequest.Headers.Add("Origin", "https://docresa.example");
        limitedRequest.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
        using var limited = await client.SendAsync(limitedRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Disabled_confirmation_and_recovery_return_capability_errors()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        using var bootstrapResponse = await client.GetAsync("/auth/csrf");
        var bootstrap = await bootstrapResponse.Content.ReadFromJsonAsync<CsrfBootstrapResponse>();
        Assert.NotNull(bootstrap);

        using var confirmation = new HttpRequestMessage(HttpMethod.Post, "/auth/confirmation/request")
        {
            Content = JsonContent.Create(new EmailRequest("person@example.test"))
        };
        confirmation.Headers.Add("Origin", "https://docresa.example");
        confirmation.Headers.Add("X-CSRF-TOKEN", bootstrap.RequestToken);
        using var confirmationResponse = await client.SendAsync(confirmation);
        Assert.True(confirmationResponse.StatusCode == HttpStatusCode.Forbidden, await confirmationResponse.Content.ReadAsStringAsync());
        var confirmationProblem = await confirmationResponse.Content.ReadFromJsonAsync<DocresaProblemDetails>();
        Assert.Equal("confirmation_disabled", confirmationProblem?.Code);

        using var recovery = new HttpRequestMessage(HttpMethod.Post, "/auth/password/forgot")
        {
            Content = JsonContent.Create(new EmailRequest("person@example.test"))
        };
        recovery.Headers.Add("Origin", "https://docresa.example");
        recovery.Headers.Add("X-CSRF-TOKEN", bootstrap.RequestToken);
        using var recoveryResponse = await client.SendAsync(recovery);
        Assert.Equal(HttpStatusCode.Forbidden, recoveryResponse.StatusCode);
        var recoveryProblem = await recoveryResponse.Content.ReadFromJsonAsync<DocresaProblemDetails>();
        Assert.Equal("recovery_disabled", recoveryProblem?.Code);
    }
}
