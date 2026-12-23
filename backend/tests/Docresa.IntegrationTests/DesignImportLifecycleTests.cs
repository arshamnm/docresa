using System.Net;
using System.Net.Http.Json;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class DesignImportLifecycleTests
{
    [Fact]
    public async Task Worker_imports_openraster_layers_and_exposes_owner_scoped_review_preview()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"ora-import-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var png = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "asset-raster.png"));
        var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4));
        var oraBytes = BuildOra(png, checked((int)width), checked((int)height));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/design-imports/upload?format=ora") { Content = new ByteArrayContent(oraBytes) };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        AddSecurity(request, csrf);
        using var upload = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var session = await upload.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (session.State is "queued" or "running" && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(250);
            using var status = await client.GetAsync($"/api/v1/design-imports/{session.Id}");
            session = await status.Content.ReadFromJsonAsync<DesignImportResponse>();
            Assert.NotNull(session);
        }
        Assert.Equal("needs_review", session.State);
        using var preview = await client.GetAsync($"/api/v1/design-imports/{session.Id}/preview");
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var draft = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
        var element = draft.RootElement.GetProperty("elements").EnumerateArray().Single();
        Assert.Equal("image", element.GetProperty("kind").GetString());
        Assert.Equal("Raster layer", element.GetProperty("name").GetString());
        var importedAssetId = element.GetProperty("assetId").GetGuid();
        using var asset = await client.GetAsync($"/api/v1/assets/{importedAssetId}");
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        Assert.Equal(png, await asset.Content.ReadAsByteArrayAsync());
        var documentId = await CommitImportedDocumentAsync(client, session, csrf, "ORA import");
        using var document = await client.GetAsync($"/api/v1/documents/{documentId}");
        using var persisted = JsonDocument.Parse(await document.Content.ReadAsStringAsync());
        Assert.Equal(importedAssetId, persisted.RootElement.GetProperty("design").GetProperty("elements")[0].GetProperty("assetId").GetGuid());
    }

    [Fact]
    public async Task Worker_normalizes_png_imports_into_a_single_editable_image_layer()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"raster-import-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var png = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "asset-raster.png"));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/design-imports/upload?format=png") { Content = new ByteArrayContent(png) };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        AddSecurity(request, csrf);
        using var upload = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var session = await upload.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (session.State is "queued" or "running" && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(250);
            using var status = await client.GetAsync($"/api/v1/design-imports/{session.Id}");
            session = await status.Content.ReadFromJsonAsync<DesignImportResponse>();
            Assert.NotNull(session);
        }
        Assert.Equal("needs_review", session.State);
        using var preview = await client.GetAsync($"/api/v1/design-imports/{session.Id}/preview");
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var draft = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
        var element = draft.RootElement.GetProperty("elements").EnumerateArray().Single();
        Assert.Equal("image", element.GetProperty("kind").GetString());
        var importedAssetId = element.GetProperty("assetId").GetGuid();
        using var asset = await client.GetAsync($"/api/v1/assets/{importedAssetId}");
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        using var report = JsonDocument.Parse(session.ReportJson);
        Assert.Empty(report.RootElement.GetProperty("entries").EnumerateArray());
        var documentId = await CommitImportedDocumentAsync(client, session, csrf, "PNG import");
        using var document = await client.GetAsync($"/api/v1/documents/{documentId}");
        using var persisted = JsonDocument.Parse(await document.Content.ReadAsStringAsync());
        Assert.Equal(importedAssetId, persisted.RootElement.GetProperty("design").GetProperty("elements")[0].GetProperty("assetId").GetGuid());
    }

    [Fact]
    public async Task Worker_sanitizes_supported_svg_into_an_acknowledgeable_vector_fallback()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"svg-import-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 20 10\"><rect x=\"1\" y=\"1\" width=\"18\" height=\"8\" fill=\"#336699\"/></svg>");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/design-imports/upload?format=svg") { Content = new ByteArrayContent(svg) };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        AddSecurity(request, csrf);
        using var upload = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var session = await upload.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (session.State is "queued" or "running" && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(250);
            using var status = await client.GetAsync($"/api/v1/design-imports/{session.Id}");
            session = await status.Content.ReadFromJsonAsync<DesignImportResponse>();
            Assert.NotNull(session);
        }
        Assert.Equal("needs_review", session.State);
        Assert.Contains("svg_sanitized_vector_fallback", session.ReportJson, StringComparison.Ordinal);
        using var preview = await client.GetAsync($"/api/v1/design-imports/{session.Id}/preview");
        using var draft = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
        var assetId = draft.RootElement.GetProperty("elements")[0].GetProperty("assetId").GetGuid();
        using var asset = await client.GetAsync($"/api/v1/assets/{assetId}");
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        Assert.Equal("image/svg+xml", asset.Content.Headers.ContentType?.MediaType);
        var documentId = await CommitImportedDocumentAsync(client, session, csrf, "SVG import", ["svg-vector-fallback"]);
        using var document = await client.GetAsync($"/api/v1/documents/{documentId}");
        using var persisted = JsonDocument.Parse(await document.Content.ReadAsStringAsync());
        Assert.Equal(assetId, persisted.RootElement.GetProperty("design").GetProperty("elements")[0].GetProperty("assetId").GetGuid());
    }

    [Fact]
    public async Task Worker_imports_supported_psd_layer_through_the_isolated_cli()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"psd-import-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var psd = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "import-raster.psd"));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/design-imports/upload?format=psd") { Content = new ByteArrayContent(psd) };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        AddSecurity(request, csrf);
        using var upload = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var session = await upload.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (session.State is "queued" or "running" && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(250);
            using var status = await client.GetAsync($"/api/v1/design-imports/{session.Id}");
            session = await status.Content.ReadFromJsonAsync<DesignImportResponse>();
            Assert.NotNull(session);
        }
        Assert.Equal("needs_review", session.State);
        using var preview = await client.GetAsync($"/api/v1/design-imports/{session.Id}/preview");
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var draft = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
        var element = draft.RootElement.GetProperty("elements").EnumerateArray().Single();
        Assert.Equal("image", element.GetProperty("kind").GetString());
        Assert.Equal("PSD raster layer", element.GetProperty("name").GetString());
        Assert.Equal(2, element.GetProperty("transform")[4].GetInt32());
        var importedAssetId = element.GetProperty("assetId").GetGuid();
        using var asset = await client.GetAsync($"/api/v1/assets/{importedAssetId}");
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        var documentId = await CommitImportedDocumentAsync(client, session, csrf, "PSD import");
        using var document = await client.GetAsync($"/api/v1/documents/{documentId}");
        using var persisted = JsonDocument.Parse(await document.Content.ReadAsStringAsync());
        Assert.Equal(importedAssetId, persisted.RootElement.GetProperty("design").GetProperty("elements")[0].GetProperty("assetId").GetGuid());
    }

    [Fact]
    public async Task Canceling_running_ora_import_removes_promoted_layer_assets_and_quota()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"cancel-ora-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var png = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "asset-raster.png"));
        var width = checked((int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4)));
        var height = checked((int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4)));
        var oraBytes = BuildOra(png, width, height, layerCount: 40);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/design-imports/upload?format=ora") { Content = new ByteArrayContent(oraBytes) };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        AddSecurity(request, csrf);
        using var upload = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var session = await upload.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);

        Guid ownerId;
        Guid sourceAssetId;
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            var import = await database.DesignImports.SingleAsync(item => item.Id == session.Id);
            ownerId = import.OwnerId;
            sourceAssetId = import.SourceAssetId;
        }
        var firstLayerDeadline = DateTimeOffset.UtcNow.AddSeconds(20);
        var promotedCount = 0;
        while (DateTimeOffset.UtcNow < firstLayerDeadline && promotedCount == 0)
        {
            await Task.Delay(100);
            using var scope = factory.Services.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            promotedCount = await database.Assets.CountAsync(asset => asset.OwnerId == ownerId && asset.Id != sourceAssetId);
        }
        Assert.True(promotedCount > 0, "The worker did not promote an ORA layer before the cancellation window.");
        using var current = await client.GetAsync($"/api/v1/design-imports/{session.Id}");
        session = await current.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);
        using var cancel = await SendAsync(client, $"/api/v1/design-imports/{session.Id}/cancel", new VersionRequest(session.Version), csrf);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var cleanupDeadline = DateTimeOffset.UtcNow.AddSeconds(20);
        var remainingOutputs = -1;
        long usedBytes = -1;
        long sourceBytes = -1;
        while (DateTimeOffset.UtcNow < cleanupDeadline && remainingOutputs != 0)
        {
            await Task.Delay(150);
            using var scope = factory.Services.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            remainingOutputs = await database.Assets.CountAsync(asset => asset.OwnerId == ownerId && asset.Id != sourceAssetId);
            sourceBytes = await database.Assets.Where(asset => asset.Id == sourceAssetId).Select(asset => asset.ByteSize).SingleAsync();
            usedBytes = await database.UserStorageUsages.Where(usage => usage.OwnerId == ownerId).Select(usage => usage.UsedBytes).SingleAsync();
        }
        Assert.Equal(0, remainingOutputs);
        Assert.Equal(sourceBytes, usedBytes);
    }

    [Fact]
    public async Task Worker_reclaims_expired_lease_and_replaces_orphaned_import_output()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"orphan-import-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var png = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "asset-raster.png"));
        async Task<AssetResponse> UploadPng()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/assets") { Content = new ByteArrayContent(png) };
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            AddSecurity(request, csrf);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<AssetResponse>())!;
        }
        var source = await UploadPng();
        var orphan = await UploadPng();
        Guid ownerId;
        Guid importId;
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            ownerId = await database.Assets.Where(asset => asset.Id == source.Id).Select(asset => asset.OwnerId).SingleAsync();
            importId = Guid.NewGuid();
            database.DesignImports.Add(new DesignImport
            {
                Id = importId, OwnerId = ownerId, SourceAssetId = source.Id, DetectedFormat = "png", State = "running",
                LeaseToken = Guid.NewGuid(), LeaseOwner = "interrupted-worker", LeaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-10),
                ReportJson = "{\"entries\":[]}", Version = 2, AcquisitionCount = 1,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-20), UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
            });
            var outputAsset = await database.Assets.SingleAsync(asset => asset.Id == orphan.Id);
            outputAsset.State = "staging";
            outputAsset.DesignImportId = importId;
            outputAsset.CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
            await database.SaveChangesAsync();
        }

        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        string state;
        do
        {
            await Task.Delay(250);
            using var scope = factory.Services.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            state = await database.DesignImports.Where(item => item.Id == importId).Select(item => item.State).SingleAsync();
        } while (state is "queued" or "running" && DateTimeOffset.UtcNow < deadline);
        Assert.Equal("needs_review", state);
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            var staleOutput = await database.Assets.AsNoTracking().Where(asset => asset.Id == orphan.Id)
                .Select(asset => new { asset.State, asset.DesignImportId }).SingleOrDefaultAsync();
            Assert.True(staleOutput is null, $"The retry must remove stale output from the interrupted attempt. Persisted stale state: {staleOutput?.State ?? "missing"}; import link: {staleOutput?.DesignImportId?.ToString() ?? "none"}.");
            var importedAssetId = JsonDocument.Parse(await database.DesignImports.Where(item => item.Id == importId).Select(item => item.NormalizedDraftJson!).SingleAsync())
                .RootElement.GetProperty("elements")[0].GetProperty("assetId").GetGuid();
            var importedAsset = await database.Assets.SingleAsync(asset => asset.Id == importedAssetId);
            Assert.Equal("ready", importedAsset.State);
            Assert.Null(importedAsset.DesignImportId);
            var usedBytes = await database.UserStorageUsages.Where(usage => usage.OwnerId == ownerId).Select(usage => usage.UsedBytes).SingleAsync();
            Assert.Equal(source.ByteSize + importedAsset.ByteSize, usedBytes);
        }
    }

    [Fact]
    public async Task Import_session_is_owned_versioned_fenced_and_commits_once()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"imports-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var pngPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "asset-raster.png");
        using var uploadRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/assets") { Content = new ByteArrayContent(await File.ReadAllBytesAsync(pngPath)) };
        uploadRequest.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        AddSecurity(uploadRequest, csrf);
        using var upload = await client.SendAsync(uploadRequest);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var asset = await upload.Content.ReadFromJsonAsync<AssetResponse>();
        Assert.NotNull(asset);

        using var create = await SendAsync(client, "/api/v1/design-imports", new CreateDesignImportRequest(asset.Id, "psd"), csrf);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var session = await create.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);
        using (var scope = factory.Services.CreateScope())
        {
            var leases = scope.ServiceProvider.GetRequiredService<DesignImportLeaseService>();
            var lease = await leases.ClaimNextAsync("integration-worker", TimeSpan.FromMinutes(1), CancellationToken.None);
            Assert.NotNull(lease);
            Assert.Equal(session.Id, lease.ImportId);
            const string report = "{\"entries\":[{\"id\":\"text-rasterized\",\"code\":\"text_rasterized\",\"severity\":\"warning\",\"sourcePath\":\"Title\",\"affectedElementIds\":[],\"result\":\"rasterized\",\"message\":\"Text was rasterized.\"}]}";
            Assert.True(await leases.CompleteAsync(lease.ImportId, lease.LeaseToken, Design(), report, null, CancellationToken.None));
            Assert.False(await leases.CompleteAsync(lease.ImportId, lease.LeaseToken, Design(), "{}", null, CancellationToken.None));
        }

        using var read = await client.GetAsync($"/api/v1/design-imports/{session.Id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        session = await read.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);
        Assert.Equal("needs_review", session.State);
        using (var preview = await client.GetAsync($"/api/v1/design-imports/{session.Id}/preview"))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            using var previewJson = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
            Assert.Equal(1, previewJson.RootElement.GetProperty("schemaVersion").GetInt32());
        }
        var commitId = Guid.NewGuid();
        using var denied = await SendAsync(client, $"/api/v1/design-imports/{session.Id}/commit", new CommitDesignImportRequest(session.Version, commitId, "واردشده"), csrf);
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        using var committedResponse = await SendAsync(client, $"/api/v1/design-imports/{session.Id}/commit", new CommitDesignImportRequest(session.Version, commitId, "واردشده", ["text-rasterized"]), csrf);
        Assert.True(committedResponse.StatusCode == HttpStatusCode.OK, await committedResponse.Content.ReadAsStringAsync());
        var committed = await committedResponse.Content.ReadFromJsonAsync<DesignImportCommitResponse>();
        Assert.NotNull(committed);
        using var retry = await SendAsync(client, $"/api/v1/design-imports/{session.Id}/commit", new CommitDesignImportRequest(session.Version, commitId, "واردشده", ["text-rasterized"]), csrf);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(committed.DocumentId, (await retry.Content.ReadFromJsonAsync<DesignImportCommitResponse>())?.DocumentId);
        using var document = await client.GetAsync($"/api/v1/documents/{committed.DocumentId}");
        Assert.Equal(HttpStatusCode.OK, document.StatusCode);
        using var parsed = JsonDocument.Parse(await document.Content.ReadAsStringAsync());
        Assert.Equal(0, parsed.RootElement.GetProperty("design").GetProperty("elements").GetArrayLength());

        var psdSource = new byte[] { (byte)'8', (byte)'B', (byte)'P', (byte)'S', 0, 1, 0, 0, 0, 0 };
        using var sourceUpload = new HttpRequestMessage(HttpMethod.Post, "/api/v1/design-imports/upload?format=psd")
        {
            Content = new ByteArrayContent(psdSource)
        };
        sourceUpload.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        AddSecurity(sourceUpload, csrf);
        using var queuedResponse = await client.SendAsync(sourceUpload);
        Assert.Equal(HttpStatusCode.Accepted, queuedResponse.StatusCode);
        var queued = await queuedResponse.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(queued);
        Assert.Equal("queued", queued.State);
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            var sourceAssetId = await database.DesignImports.Where(item => item.Id == queued.Id).Select(item => item.SourceAssetId).SingleAsync();
            Assert.Equal("staging", await database.Assets.Where(asset => asset.Id == sourceAssetId).Select(asset => asset.State).SingleAsync());
            using var rawSourceRead = await client.GetAsync($"/api/v1/assets/{sourceAssetId}");
            Assert.Equal(HttpStatusCode.NotFound, rawSourceRead.StatusCode);
        }
    }

    [Fact]
    public async Task Commit_of_expired_import_returns_gone()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExceptionHandler>();
            services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
        }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"expired-imports-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var pngPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "asset-raster.png");
        using var uploadRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/assets") { Content = new ByteArrayContent(await File.ReadAllBytesAsync(pngPath)) };
        uploadRequest.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        AddSecurity(uploadRequest, csrf);
        using var upload = await client.SendAsync(uploadRequest);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var asset = await upload.Content.ReadFromJsonAsync<AssetResponse>();
        Assert.NotNull(asset);
        using var create = await SendAsync(client, "/api/v1/design-imports", new CreateDesignImportRequest(asset.Id, "psd"), csrf);
        var session = await create.Content.ReadFromJsonAsync<DesignImportResponse>();
        Assert.NotNull(session);

        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            var row = await database.DesignImports.SingleAsync(item => item.Id == session.Id);
            row.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await database.SaveChangesAsync();
        }
        using var response = await SendAsync(client, $"/api/v1/design-imports/{session.Id}/commit",
            new CommitDesignImportRequest(session.Version, Guid.NewGuid(), "Expired"), csrf);
        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Equal("import_expired", (await response.Content.ReadFromJsonAsync<DocresaProblemDetails>())?.Code);
    }

    private static string Design() => JsonSerializer.Serialize(new { schemaVersion = 1, page = new { width = 210, height = 297, unit = "mm", background = new { kind = "color", color = "#ffffff" } }, elements = Array.Empty<object>(), variables = Array.Empty<object>(), guides = Array.Empty<object>() });
    private static async Task<Guid> CommitImportedDocumentAsync(HttpClient client, DesignImportResponse session, string csrf,
        string title, IReadOnlyList<string>? warningIds = null)
    {
        var commitId = Guid.NewGuid();
        var request = new CommitDesignImportRequest(session.Version, commitId, title, warningIds);
        using var response = await SendAsync(client, $"/api/v1/design-imports/{session.Id}/commit", request, csrf);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var first = await response.Content.ReadFromJsonAsync<DesignImportCommitResponse>();
        Assert.NotNull(first);
        using var retry = await SendAsync(client, $"/api/v1/design-imports/{session.Id}/commit", request, csrf);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var second = await retry.Content.ReadFromJsonAsync<DesignImportCommitResponse>();
        Assert.NotNull(second);
        Assert.Equal(first.DocumentId, second.DocumentId);
        return first.DocumentId;
    }
    private static byte[] BuildOra(byte[] png, int width, int height, int layerCount = 1)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            static void Add(ZipArchive target, string name, byte[] bytes, CompressionLevel level = CompressionLevel.Optimal)
            {
                using var stream = target.CreateEntry(name, level).Open();
                stream.Write(bytes);
            }
            Add(archive, "mimetype", Encoding.ASCII.GetBytes("image/openraster"), CompressionLevel.NoCompression);
            var layers = string.Concat(Enumerable.Range(1, layerCount).Select(index =>
            {
                var name = layerCount == 1 ? "Raster layer" : $"Raster layer {index}";
                return $"<layer name=\"{name}\" src=\"data/layer.png\" x=\"4\" y=\"7\"/>";
            }));
            Add(archive, "stack.xml", Encoding.UTF8.GetBytes($"<image version=\"0.0.1\" w=\"{width}\" h=\"{height}\" name=\"integration\"><stack>{layers}</stack></image>"));
            Add(archive, "data/layer.png", png);
        }
        return output.ToArray();
    }
    private static async Task<string> BootstrapAsync(HttpClient client) { using var response = await client.GetAsync("/auth/csrf"); return (await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>())!.RequestToken; }
    private static async Task<HttpResponseMessage> SendAsync<T>(HttpClient client, string path, T value, string csrf)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(value) }; AddSecurity(request, csrf); return await client.SendAsync(request);
    }
    private static void AddSecurity(HttpRequestMessage request, string csrf) { request.Headers.Add("Origin", "https://docresa.example"); request.Headers.Add("X-CSRF-TOKEN", csrf); }
}
