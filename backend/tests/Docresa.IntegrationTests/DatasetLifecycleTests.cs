using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class DatasetLifecycleTests
{
    [Fact]
    public async Task Owner_can_save_retry_and_reopen_dataset_with_version_conflicts()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"datasets-{Guid.NewGuid():N}@example.test";
        using (var register = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(register.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        using var create = await SendAsync(client, "/api/v1/datasets", new CreateDatasetRequest("گیرندگان فارسی"), csrf);
        Assert.True(create.StatusCode == HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var created = await create.Content.ReadFromJsonAsync<DatasetResponse>();
        Assert.NotNull(created);
        Assert.Equal(created.ETag, create.Headers.ETag?.Tag);

        var saveId = Guid.NewGuid();
        var data = Data("00017");
        using var save = await SendAsync(client, $"/api/v1/datasets/{created.Id}/revisions", new SaveDatasetRevisionRequest(saveId, JsonDocument.Parse(data).RootElement), csrf, created.ETag);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var saved = await save.Content.ReadFromJsonAsync<DatasetSaveResponse>();
        Assert.NotNull(saved);

        using var retry = await SendAsync(client, $"/api/v1/datasets/{created.Id}/revisions", new SaveDatasetRevisionRequest(saveId, JsonDocument.Parse(data).RootElement), csrf, created.ETag);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(saved.RevisionId, (await retry.Content.ReadFromJsonAsync<DatasetSaveResponse>())?.RevisionId);
        using var reused = await SendAsync(client, $"/api/v1/datasets/{created.Id}/revisions", new SaveDatasetRevisionRequest(saveId, JsonDocument.Parse(Data("17")).RootElement), csrf, created.ETag);
        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
        using var stale = await SendAsync(client, $"/api/v1/datasets/{created.Id}/revisions", new SaveDatasetRevisionRequest(Guid.NewGuid(), JsonDocument.Parse(Data("18")).RootElement), csrf, created.ETag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        using var reopen = await client.GetAsync($"/api/v1/datasets/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, reopen.StatusCode);
        var current = await reopen.Content.ReadFromJsonAsync<DatasetResponse>();
        Assert.Equal(saved.RevisionId, current?.CurrentRevisionId);
        Assert.Equal("00017", current?.Data.GetProperty("rows")[0][0].GetString());
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        var csrf = await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>();
        Assert.NotNull(csrf);
        return csrf.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendAsync<T>(HttpClient client, string path, T value, string csrf, string? etag = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(value) };
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        return await client.SendAsync(request);
    }

    private static string Data(string value) => JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        columns = new[] { new { id = "653b820e-e4d9-41e3-a9b5-0c8bed56631a", header = "شناسه" } },
        rows = new[] { new[] { value } }
    });
}
