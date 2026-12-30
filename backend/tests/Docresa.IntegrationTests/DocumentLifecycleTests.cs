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

public sealed class DocumentLifecycleTests
{
    [Fact]
    public async Task Template_selection_creates_an_independent_owned_document()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"templates-{Guid.NewGuid():N}@example.test";
        using var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf);
        Assert.Contains(registration.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.Accepted });
        csrf = await BootstrapAsync(client);
        using var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);
        using var catalog = await client.GetAsync("/api/v1/document-templates?limit=1");
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        var page = await catalog.Content.ReadFromJsonAsync<Docresa.Api.Services.DocumentTemplatePage>();
        var template = Assert.Single(page!.Items);
        using var missing = await SendAsync(client, "/api/v1/documents/from-template", new CreateFromTemplateRequest("missing"), csrf);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var create = await SendAsync(client, "/api/v1/documents/from-template", new CreateFromTemplateRequest(template.Id), csrf);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var document = await create.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(document);
        Assert.Equal(template.Title, document.Title);
        Assert.Equal(template.Design.GetRawText(), document.Design.GetRawText());
        using var second = await SendAsync(client, "/api/v1/documents/from-template", new CreateFromTemplateRequest(template.Id), csrf);
        var copy = await second.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(copy);
        Assert.NotEqual(document.Id, copy.Id);
        using var reopen = await client.GetAsync($"/api/v1/documents/{document.Id}");
        Assert.Equal(HttpStatusCode.OK, reopen.StatusCode);
    }

    [Fact]
    public async Task Owner_can_create_save_retry_reopen_rename_duplicate_and_delete_with_etags()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"documents-{Guid.NewGuid():N}@example.test";
        using (var register = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(register.StatusCode == HttpStatusCode.Accepted || register.StatusCode == HttpStatusCode.Created || register.StatusCode == HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        using var create = await SendAsync(client, "/api/v1/documents", new CreateDocumentRequest("سند نخست", 210, 297, "#123456"), csrf);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(created);
        Assert.Equal("#123456", created.Design.GetProperty("page").GetProperty("background").GetProperty("color").GetString());
        var originalEtag = create.Headers.ETag?.Tag;
        Assert.Equal(created.ETag, originalEtag);

        using var missingPrecondition = await SendAsync(client, $"/api/v1/documents/{created.Id}/revisions", new SaveDocumentRevisionRequest(Guid.NewGuid(), JsonDocument.Parse(Design("saved")).RootElement), csrf);
        Assert.Equal((HttpStatusCode)428, missingPrecondition.StatusCode);
        var current = await missingPrecondition.Content.ReadFromJsonAsync<DocresaProblemDetails>();
        Assert.Equal("precondition_required", current?.Code);

        using var emptySaveId = await SendAsync(client, $"/api/v1/documents/{created.Id}/revisions", new SaveDocumentRevisionRequest(Guid.Empty, JsonDocument.Parse(Design("saved")).RootElement), csrf, originalEtag);
        Assert.Equal(HttpStatusCode.BadRequest, emptySaveId.StatusCode);
        Assert.Equal("invalid_save_id", (await emptySaveId.Content.ReadFromJsonAsync<DocresaProblemDetails>())?.Code);

        var saveId = Guid.NewGuid();
        using var save = await SendAsync(client, $"/api/v1/documents/{created.Id}/revisions", new SaveDocumentRevisionRequest(saveId, JsonDocument.Parse(Design("saved")).RootElement), csrf, originalEtag);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var saved = await save.Content.ReadFromJsonAsync<DocumentSaveResponse>();
        Assert.NotNull(saved);

        using var retry = await SendAsync(client, $"/api/v1/documents/{created.Id}/revisions", new SaveDocumentRevisionRequest(saveId, JsonDocument.Parse(Design("saved")).RootElement), csrf, originalEtag);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(saved.RevisionId, (await retry.Content.ReadFromJsonAsync<DocumentSaveResponse>())?.RevisionId);
        using var reusedId = await SendAsync(client, $"/api/v1/documents/{created.Id}/revisions", new SaveDocumentRevisionRequest(saveId, JsonDocument.Parse(Design("different")).RootElement), csrf, originalEtag);
        Assert.Equal(HttpStatusCode.Conflict, reusedId.StatusCode);

        using var stale = await SendAsync(client, $"/api/v1/documents/{created.Id}/revisions", new SaveDocumentRevisionRequest(Guid.NewGuid(), JsonDocument.Parse(Design("new")).RootElement), csrf, originalEtag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        var staleProblem = await stale.Content.ReadFromJsonAsync<DocresaProblemDetails>();
        Assert.Equal(saved.ETag, staleProblem?.CurrentEtag);
        Assert.Equal(saved.RevisionId, staleProblem?.CurrentRevisionId);

        using var reopen = await client.GetAsync($"/api/v1/documents/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, reopen.StatusCode);
        Assert.Equal(saved.RevisionId, (await reopen.Content.ReadFromJsonAsync<DocumentResponse>())?.CurrentRevisionId);
        using var rename = await SendAsync(client, $"/api/v1/documents/{created.Id}", new RenameDocumentRequest("عنوان تازه"), csrf, saved.ETag, HttpMethod.Patch);
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        var renamed = await rename.Content.ReadFromJsonAsync<DocumentSummary>();
        Assert.NotNull(renamed);
        using var duplicate = await SendAsync(client, $"/api/v1/documents/{created.Id}/duplicate", new DuplicateDocumentRequest(saved.RevisionId, "رونوشت"), csrf);
        Assert.Equal(HttpStatusCode.Created, duplicate.StatusCode);
        var copy = await duplicate.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(copy);
        Assert.NotEqual(created.Id, copy.Id);

        using var delete = await SendAsync<object?>(client, $"/api/v1/documents/{created.Id}", null, csrf, renamed.ETag, HttpMethod.Delete);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        using var deleted = await client.GetAsync($"/api/v1/documents/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, deleted.StatusCode);
        using var retained = await client.GetAsync($"/api/v1/documents/{created.Id}/revisions/{saved.RevisionId}");
        Assert.Equal(HttpStatusCode.OK, retained.StatusCode);
        using var listed = await client.GetAsync("/api/v1/documents");
        Assert.DoesNotContain((await listed.Content.ReadFromJsonAsync<DocumentListResponse>())!.Items, item => item.Id == created.Id);
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        var csrf = await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>();
        Assert.NotNull(csrf);
        return csrf.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendAsync<T>(HttpClient client, string path, T? value, string csrf, string? etag = null, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path);
        if (value is not null) request.Content = JsonContent.Create(value);
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        return await client.SendAsync(request);
    }

    private static string Design(string name) => JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        page = new { width = 210, height = 297, unit = "mm", background = new { kind = "color", color = name == "different" ? "#eeeeee" : "#ffffff" } },
        elements = Array.Empty<object>(), variables = Array.Empty<object>(), guides = Array.Empty<object>()
    });
}
