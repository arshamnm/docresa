using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Docresa.Api.Services;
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
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using System.Threading.RateLimiting;
using System.Security.Cryptography.X509Certificates;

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
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var trustedProxyAddress = builder.Configuration["DOCRESA_TRUSTED_PROXY_ADDRESS"];
    if (IPAddress.TryParse(trustedProxyAddress, out var trustedProxy))
        options.KnownProxies.Add(trustedProxy);
});
builder.Services.AddOpenApi("v1");
builder.Services.AddHealthChecks().AddCheck<DocresaReadinessHealthCheck>("readiness", tags: ["ready"]);
builder.Services.AddDocresaConfiguration();
builder.Services.AddSingleton<SvgAssetSanitizer>();
var configuration = DocresaConfigurationLoader.LoadFromEnvironment();
builder.Services.AddSingleton<IAccountEmailSender>(services =>
    new AccountEmailSender(configuration, services.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>()));
builder.Services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));
builder.Services.AddDocresaDocumentValidation(Path.Combine(AppContext.BaseDirectory, "document-schema", "v1", "document.schema.json"));
if (!string.IsNullOrWhiteSpace(configuration.Database.ConnectionString))
{
    builder.Services.AddDocresaPersistence(configuration.Database.ConnectionString);
    builder.Services.AddIdentity<AppUser, IdentityRole<Guid>>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.SignIn.RequireConfirmedEmail = configuration.Accounts.RequireConfirmedEmail;
            options.Password.RequiredLength = 12;
            options.Password.RequiredUniqueChars = 1;
            options.Password.RequireDigit = false;
            options.Password.RequireLowercase = false;
            options.Password.RequireUppercase = false;
            options.Password.RequireNonAlphanumeric = false;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
        .AddEntityFrameworkStores<DocresaDbContext>()
        .AddDefaultTokenProviders();
    builder.Services.AddHostedService<AccountPurgeService>();
    builder.Services.ConfigureApplicationCookie(options =>
    {
        var isDevelopment = builder.Environment.IsDevelopment();
        options.Cookie.Name = isDevelopment ? "docresa-dev" : "__Host-docresa";
        options.Cookie.Path = "/";
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
    if (!string.IsNullOrWhiteSpace(configuration.Identity.KeyRingPath))
    {
        var protection = builder.Services.AddDataProtection()
            .SetApplicationName("Docresa")
            .PersistKeysToFileSystem(new DirectoryInfo(configuration.Identity.KeyRingPath));
        if (!builder.Environment.IsDevelopment())
        {
            protection.ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(
                configuration.Identity.KeyEncryptionCertificatePath,
                configuration.Identity.KeyEncryptionCertificatePassword));
        }
    }
}
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(15));
builder.Services.AddAntiforgery(options =>
{
    var isDevelopment = builder.Environment.IsDevelopment();
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = isDevelopment ? "docresa-csrf-dev" : "__Host-docresa-csrf";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth-login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("auth-account", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        await context.HttpContext.Response.WriteAsJsonAsync(new DocresaProblemDetails
        {
            Type = "about:blank",
            Title = "درخواست‌های ورود بیش از حد مجاز است.",
            Status = StatusCodes.Status429TooManyRequests,
            Instance = context.HttpContext.Request.Path,
            Code = "rate_limited",
            TraceId = context.HttpContext.TraceIdentifier,
            RetryAfterSeconds = 900
        }, options: null, contentType: "application/problem+json", cancellationToken: cancellationToken);
    };
});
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
app.UseMiddleware<BrowserOriginValidationMiddleware>();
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
app.UseForwardedHeaders();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
if (!string.IsNullOrWhiteSpace(configuration.Database.ConnectionString))
    app.UseMiddleware<ActiveAccountMiddleware>();
app.UseMiddleware<AntiforgeryValidationMiddleware>();
app.UseAuthorization();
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
