using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Diagnostics;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class OwnershipIsolationTests
{
    [Fact]
    public async Task Accounts_cannot_read_or_mutate_foreign_documents_revisions_or_assets_and_data_survives_restart()
    {
        var emailA = $"isolation-a-{Guid.NewGuid():N}@example.test";
        const string passwordA = "IsolationPassword123";
        var documentId = Guid.Empty;
        var revisionId = Guid.Empty;
        var etag = string.Empty;

        using (var firstHost = CreateFactory())
        using (var owner = firstHost.CreateClient())
        {
            var csrf = await RegisterAndLoginAsync(owner, emailA, passwordA);
            using var create = await SendJsonAsync(owner, HttpMethod.Post, "/api/v1/documents",
                new CreateDocumentRequest("سند خصوصی", 210, 297, "#123456"), csrf);
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            var document = await create.Content.ReadFromJsonAsync<DocumentResponse>();
            Assert.NotNull(document);
            documentId = document.Id;
            revisionId = document.CurrentRevisionId;
            etag = document.ETag;

            csrf = await BootstrapAsync(owner);
            using var logout = await SendJsonAsync<object>(owner, HttpMethod.Post, "/auth/logout", null, csrf);
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
            using (var denied = await owner.GetAsync("/api/v1/documents")) Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }

        using (var restartedHost = CreateFactory())
        using (var ownerAfterRestart = restartedHost.CreateClient())
        {
            var csrf = await LoginAsync(ownerAfterRestart, emailA, passwordA);
            using var reopened = await ownerAfterRestart.GetAsync($"/api/v1/documents/{documentId}");
            Assert.Equal(HttpStatusCode.OK, reopened.StatusCode);
            Assert.Equal(documentId, (await reopened.Content.ReadFromJsonAsync<DocumentResponse>())?.Id);

            var emailB = $"isolation-b-{Guid.NewGuid():N}@example.test";
            using var other = restartedHost.CreateClient();
            var otherCsrf = await RegisterAndLoginAsync(other, emailB, "SecondIsolationPassword456");
            using (var otherProfile = await other.GetAsync("/api/v1/account"))
                Assert.Equal(emailB, (await otherProfile.Content.ReadFromJsonAsync<AccountProfileResponse>())?.Email);
            using (var list = await other.GetAsync("/api/v1/documents"))
                Assert.Empty((await list.Content.ReadFromJsonAsync<DocumentListResponse>())!.Items);
            using (var root = await other.GetAsync($"/api/v1/documents/{documentId}")) Assert.Equal(HttpStatusCode.NotFound, root.StatusCode);
            using (var revision = await other.GetAsync($"/api/v1/documents/{documentId}/revisions/{revisionId}")) Assert.Equal(HttpStatusCode.NotFound, revision.StatusCode);

            using (var save = await SendJsonAsync(other, HttpMethod.Post, $"/api/v1/documents/{documentId}/revisions",
                       new SaveDocumentRevisionRequest(Guid.NewGuid(), documentJson()), otherCsrf, etag))
                Assert.Equal(HttpStatusCode.NotFound, save.StatusCode);
            using (var rename = await SendJsonAsync(other, HttpMethod.Patch, $"/api/v1/documents/{documentId}", new RenameDocumentRequest("دست‌کاری"), otherCsrf, etag))
                Assert.Equal(HttpStatusCode.NotFound, rename.StatusCode);
            using (var duplicate = await SendJsonAsync(other, HttpMethod.Post, $"/api/v1/documents/{documentId}/duplicate",
                       new DuplicateDocumentRequest(revisionId, "کپی بیگانه"), otherCsrf))
                Assert.Equal(HttpStatusCode.NotFound, duplicate.StatusCode);
            using (var delete = await SendJsonAsync<object>(other, HttpMethod.Delete, $"/api/v1/documents/{documentId}", null, otherCsrf, etag))
                Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);

            var pngPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "asset-raster.png");
            using var upload = new HttpRequestMessage(HttpMethod.Post, "/api/v1/assets") { Content = new ByteArrayContent(await File.ReadAllBytesAsync(pngPath)) };
            upload.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            upload.Headers.Add("Origin", "https://docresa.example");
            upload.Headers.Add("X-CSRF-TOKEN", csrf);
            using var uploaded = await ownerAfterRestart.SendAsync(upload);
            Assert.Equal(HttpStatusCode.Created, uploaded.StatusCode);
            var asset = await uploaded.Content.ReadFromJsonAsync<AssetResponse>();
            Assert.NotNull(asset);
            using (var foreignAsset = await other.GetAsync($"/api/v1/assets/{asset.Id}"))
                Assert.Equal(HttpStatusCode.NotFound, foreignAsset.StatusCode);

            using (var ownAsset = await ownerAfterRestart.GetAsync($"/api/v1/assets/{asset.Id}"))
                Assert.Equal(HttpStatusCode.OK, ownAsset.StatusCode);
        }
    }

    private static WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));

    private static async Task<string> RegisterAndLoginAsync(HttpClient client, string email, string password)
    {
        var csrf = await BootstrapAsync(client);
        using (var register = await SendJsonAsync(client, HttpMethod.Post, "/auth/register", new RegisterRequest(email, password, "آزمایش", "/workspace"), csrf))
            Assert.True(register.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        return await LoginAsync(client, email, password);
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        var csrf = await BootstrapAsync(client);
        using var login = await SendJsonAsync(client, HttpMethod.Post, "/auth/login", new LoginRequest(email, password, "/workspace"), csrf);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return await BootstrapAsync(client);
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>())!.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendJsonAsync<T>(HttpClient client, HttpMethod method, string path, T? value,
        string csrf, string? etag = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (value is not null) request.Content = JsonContent.Create(value);
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        return await client.SendAsync(request);
    }

    private static System.Text.Json.JsonElement documentJson() => System.Text.Json.JsonDocument.Parse("""
        {"schemaVersion":1,"page":{"width":210,"height":297,"unit":"mm","background":{"kind":"color","color":"#ffffff"}},"elements":[],"variables":[],"guides":[]}
        """).RootElement.Clone();
}
