using Docresa.Infrastructure.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Docresa.Api.Controllers;

[ApiController]
[Route("api/v1/capabilities")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class CapabilitiesController(IOptions<DocresaOptions> options) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<CapabilitiesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<Docresa.Api.Infrastructure.DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<Docresa.Api.Infrastructure.DocresaProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<Docresa.Api.Infrastructure.DocresaProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<Docresa.Api.Infrastructure.DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<Docresa.Api.Infrastructure.DocresaProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<Docresa.Api.Infrastructure.DocresaProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<Docresa.Api.Infrastructure.DocresaProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    public ActionResult<CapabilitiesResponse> Get()
    {
        var settings = options.Value;
        return Ok(new CapabilitiesResponse(
            settings.ConfigVersion,
            settings.Accounts.RegistrationEnabled,
            settings.Accounts.RecoveryEnabled,
            EnabledFormats: [],
            AcceptedImportTypes: [],
            Limits: new CapabilityLimits(
                settings.Limits.DesignUploadMiB,
                settings.Limits.ImageUploadMiB,
                settings.Limits.SvgUploadMiB,
                settings.Limits.DatasetUploadMiB,
                settings.Limits.DocumentJsonMiB,
                settings.Limits.DatasetJsonMiB,
                settings.Limits.MaxElements,
                settings.Limits.MaxGroupDepth,
                settings.Limits.MaxVariables,
                settings.Limits.MaxRows,
                settings.Limits.MaxColumns,
                settings.Limits.MaxCellCharacters,
                settings.Limits.MaxTextCharacters,
                settings.Limits.MaxImageMegapixels,
                settings.Limits.MaxOutputMegapixels),
            Presets: [],
            Fonts: []));
    }
}

public sealed record CapabilitiesResponse(
    string ConfigVersion,
    bool RegistrationEnabled,
    bool RecoveryEnabled,
    string[] EnabledFormats,
    string[] AcceptedImportTypes,
    CapabilityLimits Limits,
    PresetCapability[] Presets,
    FontCapability[] Fonts);

public sealed record CapabilityLimits(
    int DesignUploadMiB,
    int ImageUploadMiB,
    int SvgUploadMiB,
    int DatasetUploadMiB,
    int DocumentJsonMiB,
    int DatasetJsonMiB,
    int MaxElements,
    int MaxGroupDepth,
    int MaxVariables,
    int MaxRows,
    int MaxColumns,
    int MaxCellCharacters,
    int MaxTextCharacters,
    int MaxImageMegapixels,
    int MaxOutputMegapixels);

public sealed record PresetCapability(string Id, int WidthMm, int HeightMm);

public sealed record FontCapability(string Id, string Family, string[] Weights, string[] Scripts);
