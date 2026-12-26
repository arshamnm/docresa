using System.Net;
using System.Net.Http.Json;
using Docresa.Api.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using System.Security.Cryptography;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class AccountManagementTests
{
    [Fact]
    public async Task Expired_design_import_releases_its_staging_source_after_retention()
    {
        using var factory = new WebApplicationFactory<Program>();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var user = new AppUser
        {
            Id = Guid.NewGuid(), UserName = $"import-cleanup-{Guid.NewGuid():N}@example.test",
            Email = $"import-cleanup-{Guid.NewGuid():N}@example.test", DisplayName = "آزمایش", CreatedAt = DateTimeOffset.UtcNow
        };
        Assert.True((await services.GetRequiredService<UserManager<AppUser>>().CreateAsync(user, "CleanupPassword123")).Succeeded);
        var files = services.GetRequiredService<IPrivateFileStore>();
        var assetId = Guid.NewGuid();
        var sourceBytes = new byte[] { (byte)'8', (byte)'B', (byte)'P', (byte)'S', 0, 1 };
        using var source = new MemoryStream(sourceBytes);
        var sourceKey = await files.StageAsync(source, PrivateStorageArea.Staging, user.Id, assetId, 100);
        var canceledAssetId = Guid.NewGuid();
        using var canceledSource = new MemoryStream(sourceBytes);
        var canceledSourceKey = await files.StageAsync(canceledSource, PrivateStorageArea.Staging, user.Id, canceledAssetId, 100);
        var retainedAssetId = Guid.NewGuid();
        var retainedBytes = new byte[100];
        using var retainedSource = new MemoryStream(retainedBytes);
        var retainedKey = await files.StageAsync(retainedSource, PrivateStorageArea.Staging, user.Id, retainedAssetId, 200);
        var created = DateTimeOffset.UtcNow.AddHours(-49);
        var database = services.GetRequiredService<DocresaDbContext>();
        database.Assets.Add(new Asset
        {
            Id = assetId, OwnerId = user.Id, StorageKey = sourceKey.Value, MediaType = "application/vnd.adobe.photoshop",
            ByteSize = sourceBytes.LongLength, Checksum = Convert.ToHexStringLower(SHA256.HashData(sourceBytes)),
            State = "staging", CreatedAt = created
        });
        database.Assets.Add(new Asset
        {
            Id = canceledAssetId, OwnerId = user.Id, StorageKey = canceledSourceKey.Value, MediaType = "application/vnd.adobe.photoshop",
            ByteSize = sourceBytes.LongLength, Checksum = Convert.ToHexStringLower(SHA256.HashData(sourceBytes)),
            State = "staging", CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10)
        });
        database.Assets.Add(new Asset
        {
            Id = retainedAssetId, OwnerId = user.Id, StorageKey = retainedKey.Value, MediaType = "application/octet-stream",
            ByteSize = retainedBytes.LongLength, Checksum = Convert.ToHexStringLower(SHA256.HashData(retainedBytes)),
            State = "staging", CreatedAt = DateTimeOffset.UtcNow
        });
        database.UserStorageUsages.Add(new UserStorageUsage
        {
            OwnerId = user.Id, UsedBytes = sourceBytes.LongLength * 2 + 100, ReservedBytes = 0, Version = 1, UpdatedAt = DateTimeOffset.UtcNow
        });
        var importId = Guid.NewGuid();
        database.DesignImports.Add(new DesignImport
        {
            Id = importId, OwnerId = user.Id, SourceAssetId = assetId, DetectedFormat = "psd", State = "needs_review",
            ReportJson = "{\"entries\":[]}", Version = 2, CreatedAt = created, UpdatedAt = created,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(-25)
        });
        database.DesignImports.Add(new DesignImport
        {
            Id = Guid.NewGuid(), OwnerId = user.Id, SourceAssetId = canceledAssetId, DetectedFormat = "psd", State = "canceled",
            ReportJson = "{\"entries\":[]}", Version = 2, CreatedAt = created, UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        });
        await database.SaveChangesAsync();

        var cleanup = new Docresa.Api.Services.AccountPurgeService(
            services.GetRequiredService<IServiceScopeFactory>(),
            services.GetRequiredService<DocresaOptions>(),
            services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Docresa.Api.Services.AccountPurgeService>>());
        await cleanup.RunOnceAsync(CancellationToken.None);

        database.ChangeTracker.Clear();
        Assert.True(await database.DesignImports.AnyAsync(row => row.Id == importId));
        Assert.Equal("deletion_pending", (await database.Assets.SingleAsync(asset => asset.Id == assetId)).State);
        Assert.Equal("deletion_pending", (await database.Assets.SingleAsync(asset => asset.Id == canceledAssetId)).State);
        Assert.Equal(100, (await database.UserStorageUsages.SingleAsync(usage => usage.OwnerId == user.Id)).UsedBytes);
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await files.OpenReadAsync(sourceKey, CancellationToken.None));
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await files.OpenReadAsync(canceledSourceKey, CancellationToken.None));
    }

    [Fact]
    public async Task Profile_password_and_confirmed_deletion_disable_access_then_purge_data()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<Microsoft.AspNetCore.Diagnostics.IExceptionHandler>();
                services.AddSingleton<Microsoft.AspNetCore.Diagnostics.IExceptionHandler, TestExceptionHandler>();
                var configuration = DocresaConfigurationLoader.Load(Path.Combine(AppContext.BaseDirectory, "config", "docresa.example.json"));
                configuration.Retention.AccountPurgeHours = 1;
                configuration.Retention.UnreferencedAssetGraceHours = 24;
                services.RemoveAll<DocresaOptions>();
                services.AddSingleton(configuration);
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"account-{Guid.NewGuid():N}@example.test";
        using (var registration = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایشی", "/workspace"), csrf))
            Assert.True(registration.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.OK, await registration.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        using (var profile = await client.GetAsync("/api/v1/account"))
        {
            Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
            Assert.Equal(email, (await profile.Content.ReadFromJsonAsync<AccountProfileResponse>())?.Email);
        }
        using (var update = await SendAsync(client, "/api/v1/account", new AccountProfileRequest { DisplayName = "نام تازه" }, csrf, HttpMethod.Put))
            Assert.Equal("نام تازه", (await update.Content.ReadFromJsonAsync<AccountProfileResponse>())?.DisplayName);
        csrf = await BootstrapAsync(client);
        using (var password = await SendAsync(client, "/api/v1/account/password", new ChangePasswordRequest { CurrentPassword = "InitialPassword123", NewPassword = "ChangedPassword456" }, csrf))
            Assert.Equal(HttpStatusCode.NoContent, password.StatusCode);
        csrf = await BootstrapAsync(client);
        using (var wrongPassword = await SendAsync(client, "/api/v1/account", new DeleteAccountRequest { Password = "InitialPassword123" }, csrf, HttpMethod.Delete))
            Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        using (var deletion = await SendAsync(client, "/api/v1/account", new DeleteAccountRequest { Password = "ChangedPassword456" }, csrf, HttpMethod.Delete))
            Assert.Equal(HttpStatusCode.Accepted, deletion.StatusCode);
        using (var denied = await client.GetAsync("/api/v1/account"))
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "ChangedPassword456", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var userId = await services.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync(email);
        Assert.NotNull(userId);
        var database = services.GetRequiredService<DocresaDbContext>();
        userId!.DeletionRequestedAt = DateTimeOffset.UtcNow.AddHours(-2);
        await services.GetRequiredService<UserManager<AppUser>>().UpdateAsync(userId);
        var cleanup = new Docresa.Api.Services.AccountPurgeService(
            services.GetRequiredService<IServiceScopeFactory>(),
            services.GetRequiredService<DocresaOptions>(),
            services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Docresa.Api.Services.AccountPurgeService>>());
        await cleanup.RunOnceAsync(CancellationToken.None);
        Assert.False(await database.Users.AnyAsync(user => user.Id == userId.Id));

        database.ChangeTracker.Clear();
        var orphanOwner = new AppUser
        {
            Id = Guid.NewGuid(), UserName = $"orphan-{Guid.NewGuid():N}@example.test",
            Email = $"orphan-{Guid.NewGuid():N}@example.test", DisplayName = "آزمایش", CreatedAt = DateTimeOffset.UtcNow
        };
        var userManager = services.GetRequiredService<UserManager<AppUser>>();
        Assert.True((await userManager.CreateAsync(orphanOwner, "OrphanPassword123")).Succeeded);
        var fileStore = services.GetRequiredService<IPrivateFileStore>();
        var content = new byte[] { 1, 2, 3, 4 };
        var orphanId = Guid.NewGuid();
        using var input = new MemoryStream(content);
        var stagedKey = await fileStore.StageAsync(input, PrivateStorageArea.Staging, orphanOwner.Id, orphanId, 100);
        database.Assets.Add(new Asset
        {
            Id = orphanId, OwnerId = orphanOwner.Id, StorageKey = stagedKey.Value, MediaType = "application/octet-stream",
            ByteSize = content.LongLength, Checksum = Convert.ToHexStringLower(SHA256.HashData(content)), State = "staging",
            CreatedAt = DateTimeOffset.UtcNow.AddHours(-25)
        });
        await database.SaveChangesAsync();
        await cleanup.RunOnceAsync(CancellationToken.None);
        Assert.False(await database.Assets.AnyAsync(asset => asset.Id == orphanId));
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await fileStore.OpenReadAsync(stagedKey, CancellationToken.None));
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>())!.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendAsync<T>(HttpClient client, string path, T body, string csrf, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        return await client.SendAsync(request);
    }
}
