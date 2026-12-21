using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Documents;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var problem = new DocresaProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "درخواست معتبر نیست.",
            Type = "about:blank",
            Instance = context.HttpContext.Request.Path,
            Code = "invalid_request",
            TraceId = context.HttpContext.TraceIdentifier,
            FieldErrors = context.ModelState
                .Where(item => item.Value?.Errors.Count > 0)
                .ToDictionary(item => item.Key, _ => new[] { "invalid_value" })
        };
        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    };
});
builder.Services.AddExceptionHandler<DocresaExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi("v1");
builder.Services.AddHealthChecks().AddCheck<DocresaReadinessHealthCheck>("readiness", tags: ["ready"]);
builder.Services.AddDocresaConfiguration();
var configuration = DocresaConfigurationLoader.LoadFromEnvironment();
builder.Services.AddDocresaDocumentValidation(Path.Combine(AppContext.BaseDirectory, "document-schema", "v1", "document.schema.json"));
if (!string.IsNullOrWhiteSpace(configuration.Database.ConnectionString))
{
    builder.Services.AddDocresaPersistence(configuration.Database.ConnectionString);
}
if (!string.IsNullOrWhiteSpace(configuration.Storage.RootPath)
    && !string.IsNullOrWhiteSpace(configuration.Storage.TemporaryRootPath))
{
    builder.Services.AddDocresaPrivateStorage(
        configuration.Storage.RootPath,
        configuration.Storage.TemporaryRootPath,
        (long)configuration.Limits.MinFreeStorageMiB * 1024 * 1024);
}

var app = builder.Build();
app.UseMiddleware<ApiContractMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages(async (StatusCodeContext statusContext) =>
{
    var response = statusContext.HttpContext.Response;
    var status = response.StatusCode;
    var code = status switch
    {
        StatusCodes.Status404NotFound => "not_found",
        StatusCodes.Status401Unauthorized => "unauthorized",
        StatusCodes.Status403Forbidden => "forbidden",
        _ => "request_failed"
    };
    var problem = new DocresaProblemDetails
    {
        Type = "about:blank",
        Title = status switch
        {
            StatusCodes.Status404NotFound => "مورد درخواست یافت نشد.",
            StatusCodes.Status401Unauthorized => "برای انجام این درخواست وارد شوید.",
            StatusCodes.Status403Forbidden => "اجازه انجام این درخواست را ندارید.",
            _ => "درخواست انجام نشد."
        },
        Status = status,
        Instance = statusContext.HttpContext.Request.Path,
        Code = code,
        TraceId = statusContext.HttpContext.TraceIdentifier
    };
    response.ContentType = "application/problem+json";
    await response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
});
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/v1.json");
}
app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" }));
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
    {
        status = report.Status == HealthStatus.Healthy ? "healthy" : "unhealthy"
    })
});
app.MapControllers();
app.Run();

public partial class Program { }
