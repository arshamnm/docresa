using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Docresa.Api.Controllers;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class DatasetImportLifecycleTests
{
    [Fact]
    public async Task Csv_import_inspects_parses_preserves_text_and_commits_idempotently()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"dataset-import-{Guid.NewGuid():N}@example.test";
        using (var register = await SendJsonAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(register.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendJsonAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        const string csv = "id,name\r\n00017,\"سارا\r\nمحمدی\"\r\n";
        using var uploadRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/dataset-imports?fileName=recipients.csv")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(csv))
        };
        uploadRequest.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        uploadRequest.Headers.Add("Origin", "https://docresa.example");
        uploadRequest.Headers.Add("X-CSRF-TOKEN", csrf);
        using var upload = await client.SendAsync(uploadRequest);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var imported = await upload.Content.ReadFromJsonAsync<DatasetImportResponse>();
        Assert.NotNull(imported);
        Assert.Equal("inspected", imported.State);

        using var parse = await SendJsonAsync(client, $"/api/v1/dataset-imports/{imported.Id}/parse",
            new ParseDatasetImportRequest(imported.Version), csrf);
        Assert.Equal(HttpStatusCode.OK, parse.StatusCode);
        var parsed = await parse.Content.ReadFromJsonAsync<DatasetImportResponse>();
        Assert.NotNull(parsed);
        using var previewResponse = await client.GetAsync($"/api/v1/dataset-imports/{imported.Id}/preview");
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        using var preview = JsonDocument.Parse(await previewResponse.Content.ReadAsStringAsync());
        Assert.Equal("00017", preview.RootElement.GetProperty("rows")[0][0].GetString());
        Assert.Equal("سارا\nمحمدی", preview.RootElement.GetProperty("rows")[0][1].GetString());

        var commitRequest = new CommitDatasetImportRequest(parsed.Version, "دریافت‌کنندگان", Data: preview.RootElement.Clone());
        using var commit = await SendJsonAsync(client, $"/api/v1/dataset-imports/{imported.Id}/commit", commitRequest, csrf);
        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
        var result = await commit.Content.ReadFromJsonAsync<DatasetImportCommitResponse>();
        Assert.NotNull(result);
        using var retry = await SendJsonAsync(client, $"/api/v1/dataset-imports/{imported.Id}/commit", commitRequest, csrf);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(result.DatasetId, (await retry.Content.ReadFromJsonAsync<DatasetImportCommitResponse>())?.DatasetId);
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        var csrf = await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>();
        Assert.NotNull(csrf);
        return csrf.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendJsonAsync<T>(HttpClient client, string path, T value, string csrf)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(value) };
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        return await client.SendAsync(request);
    }
}
