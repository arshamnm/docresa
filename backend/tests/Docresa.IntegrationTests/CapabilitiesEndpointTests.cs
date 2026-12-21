using System.Net;
using System.Net.Http.Json;
using Docresa.Api.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class CapabilitiesEndpointTests
{
    [Fact]
    public async Task Returns_real_config_and_no_store_without_advertising_unimplemented_features()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/capabilities");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await response.Content.ReadFromJsonAsync<CapabilitiesResponse>();
        Assert.NotNull(body);
        Assert.Equal("phase1-v1", body.ConfigVersion);
        Assert.True(body.RegistrationEnabled);
        Assert.False(body.RecoveryEnabled);
        Assert.Empty(body.EnabledFormats);
        Assert.Empty(body.AcceptedImportTypes);
        Assert.Empty(body.Presets);
        Assert.Empty(body.Fonts);
        Assert.Equal(500, body.Limits.MaxRows);
    }
}
