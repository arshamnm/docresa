using System.Net;
using System.Net.Http.Json;
using System.Text;
using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class AssetLifecycleTests
{
    [Fact]
    public async Task Raster_assets_are_normalized_and_svg_assets_are_rebuilt_from_safe_shapes()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"assets-{Guid.NewGuid():N}@example.test";
        using (var register = await SendJsonAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(register.IsSuccessStatusCode, await register.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendJsonAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var pngPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "asset-raster.png");
        using var rasterRequest = CreateUploadRequest(await File.ReadAllBytesAsync(pngPath), "image/png", csrf);
        using var raster = await client.SendAsync(rasterRequest);
        Assert.True(raster.StatusCode == HttpStatusCode.Created, await raster.Content.ReadAsStringAsync());
        var rasterAsset = await raster.Content.ReadFromJsonAsync<AssetResponse>();
        Assert.NotNull(rasterAsset);
        Assert.Equal("image/png", rasterAsset.MediaType);
        Assert.Equal(320, rasterAsset.Width);
        Assert.Equal(160, rasterAsset.Height);
        using var rasterRead = await client.GetAsync($"/api/v1/assets/{rasterAsset.Id}");
        Assert.Equal(HttpStatusCode.OK, rasterRead.StatusCode);
        Assert.Equal("nosniff", rasterRead.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("no-store", rasterRead.Headers.CacheControl?.ToString());
        Assert.Equal((byte)137, (await rasterRead.Content.ReadAsByteArrayAsync())[0]);

        const string safeSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 40 20\"><g transform=\"translate(2 3)\"><path d=\"M0 0 L10 10 Z\" fill=\"#1a7f84\"/></g></svg>";
        using var svgRequest = CreateUploadRequest(Encoding.UTF8.GetBytes(safeSvg), "image/svg+xml", csrf);
        using var svg = await client.SendAsync(svgRequest);
        Assert.True(svg.StatusCode == HttpStatusCode.Created, await svg.Content.ReadAsStringAsync());
        var svgAsset = await svg.Content.ReadFromJsonAsync<AssetResponse>();
        Assert.NotNull(svgAsset);
        Assert.Equal("image/svg+xml", svgAsset.MediaType);
        Assert.Equal(40, svgAsset.Width);
        Assert.Equal(20, svgAsset.Height);
        using var svgRead = await client.GetAsync($"/api/v1/assets/{svgAsset.Id}");
        var sanitized = await svgRead.Content.ReadAsStringAsync();
        Assert.Contains("<path", sanitized);
        Assert.False(sanitized.Contains("<script", StringComparison.OrdinalIgnoreCase));

        const string unsafeSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><text>unsafe live text</text></svg>";
        using var unsafeRequest = CreateUploadRequest(Encoding.UTF8.GetBytes(unsafeSvg), "image/svg+xml", csrf);
        using var unsafeResponse = await client.SendAsync(unsafeRequest);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unsafeResponse.StatusCode);
        Assert.Equal("svg_text_requires_outline", (await unsafeResponse.Content.ReadFromJsonAsync<DocresaProblemDetails>())?.Code);

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
        var owner = await database.Users.SingleAsync(user => user.Email == email);
        var usage = await database.UserStorageUsages.SingleAsync(row => row.OwnerId == owner.Id);
        var assets = await database.Assets.Where(asset => asset.OwnerId == owner.Id).ToArrayAsync();
        Assert.Equal(2, assets.Length);
        Assert.Equal(0, usage.ReservedBytes);
        Assert.Equal(assets.Sum(asset => asset.ByteSize), usage.UsedBytes);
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

    private static HttpRequestMessage CreateUploadRequest(byte[] bytes, string mediaType, string csrf)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/assets")
        {
            Content = new ByteArrayContent(bytes)
        };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        return request;
    }
}
