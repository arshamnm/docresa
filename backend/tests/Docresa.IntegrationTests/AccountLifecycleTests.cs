using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class AccountLifecycleTests
{
    [Fact]
    public async Task Confirmation_and_password_recovery_are_generic_single_use_and_invalidate_old_password()
    {
        var mail = new CapturingEmailSender();
        using var factory = new LifecycleFactory(mail);
        using var client = factory.CreateClient();
        using var bootstrapResponse = await client.GetAsync("/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, bootstrapResponse.StatusCode);
        var bootstrap = await bootstrapResponse.Content.ReadFromJsonAsync<CsrfBootstrapResponse>();
        Assert.NotNull(bootstrap);

        var email = $"lifecycle-{Guid.NewGuid():N}@example.test";
        using var registration = await SendJsonAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), bootstrap.RequestToken);
        Assert.True(registration.StatusCode == HttpStatusCode.Accepted, await registration.Content.ReadAsStringAsync());
        var confirmationLink = Assert.Single(mail.Messages).Body;
        var confirmationToken = QueryValue(confirmationLink, "token");

        using var confirmation = await SendJsonAsync(client, "/auth/confirmation/complete", new ConfirmationRequest(email, confirmationToken), bootstrap.RequestToken);
        Assert.Equal(HttpStatusCode.NoContent, confirmation.StatusCode);
        using var confirmationReplay = await SendJsonAsync(client, "/auth/confirmation/complete", new ConfirmationRequest(email, confirmationToken), bootstrap.RequestToken);
        Assert.Equal(HttpStatusCode.BadRequest, confirmationReplay.StatusCode);

        using var unknownRecovery = await SendJsonAsync(client, "/auth/password/forgot", new EmailRequest("unknown@example.test"), bootstrap.RequestToken);
        using var knownRecovery = await SendJsonAsync(client, "/auth/password/forgot", new EmailRequest(email), bootstrap.RequestToken);
        Assert.Equal(HttpStatusCode.Accepted, unknownRecovery.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, knownRecovery.StatusCode);
        var resetMessage = mail.Messages.Last();
        var resetToken = QueryValue(resetMessage.Body, "token");
        const string newPassword = "ChangedPassword456";

        using var reset = await SendJsonAsync(client, "/auth/password/reset", new ResetPasswordRequest(email, resetToken, newPassword), bootstrap.RequestToken);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        using var resetReplay = await SendJsonAsync(client, "/auth/password/reset", new ResetPasswordRequest(email, resetToken, "AnotherPassword789"), bootstrap.RequestToken);
        Assert.Equal(HttpStatusCode.BadRequest, resetReplay.StatusCode);

        using var oldPassword = await SendJsonAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), bootstrap.RequestToken);
        using var newPasswordLogin = await SendJsonAsync(client, "/auth/login", new LoginRequest(email, newPassword, "/workspace"), bootstrap.RequestToken);
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newPasswordLogin.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendJsonAsync<T>(HttpClient client, string path, T request, string csrf)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(request) };
        message.Headers.Add("Origin", "https://docresa.example");
        message.Headers.Add("X-CSRF-TOKEN", csrf);
        return await client.SendAsync(message);
    }

    private static string QueryValue(string body, string key)
    {
        var marker = body.Split('\n').Single(line => line.Contains("?email=", StringComparison.Ordinal));
        var query = new Uri(marker[(marker.IndexOf("http", StringComparison.Ordinal))..]).Query;
        return query.TrimStart('?').Split('&')
            .Select(part => part.Split('=', 2))
            .Where(part => part.Length == 2)
            .Where(part => Uri.UnescapeDataString(part[0]) == key)
            .Select(part => Uri.UnescapeDataString(part[1]))
            .Single();
    }

    private sealed class LifecycleFactory(CapturingEmailSender mail) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                var path = Path.Combine(AppContext.BaseDirectory, "config", "docresa.example.json");
                var configuration = DocresaConfigurationLoader.Load(path);
                configuration.Accounts.RequireConfirmedEmail = true;
                configuration.Accounts.RecoveryEnabled = true;
                services.RemoveAll<DocresaOptions>();
                services.AddSingleton(configuration);
                services.Configure<IdentityOptions>(options => options.SignIn.RequireConfirmedEmail = true);
                services.RemoveAll<IAccountEmailSender>();
                services.AddSingleton<IAccountEmailSender>(mail);
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            });
        }
    }

    private sealed class CapturingEmailSender : IAccountEmailSender
    {
        private readonly ConcurrentQueue<SentMessage> _messages = new();
        public SentMessage[] Messages => _messages.ToArray();

        public Task SendAsync(string address, string subject, string body, CancellationToken cancellationToken = default)
        {
            _messages.Enqueue(new SentMessage(address, subject, body));
            return Task.CompletedTask;
        }
    }

    private sealed record SentMessage(string Address, string Subject, string Body);
}
