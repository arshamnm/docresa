using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Docresa.Worker;
using Docresa.Worker.Rendering;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDocresaConfiguration();
var chromiumSandboxValue = Environment.GetEnvironmentVariable("DOCRESA_CHROMIUM_SANDBOX");
var chromiumSandbox = chromiumSandboxValue is null || bool.Parse(chromiumSandboxValue);
builder.Services.AddSingleton(serviceProvider => new WorkerRenderCapture(
    chromiumSandbox: chromiumSandbox,
    logger: serviceProvider.GetRequiredService<ILogger<WorkerRenderCapture>>()));
builder.Services.AddSingleton<SvgAssetSanitizer>();
var configuration = DocresaConfigurationLoader.LoadFromEnvironment();
builder.Services.AddDocresaPersistence(configuration.Database.ConnectionString);
if (!string.IsNullOrWhiteSpace(configuration.Storage.RootPath)
    && !string.IsNullOrWhiteSpace(configuration.Storage.TemporaryRootPath))
{
    builder.Services.AddDocresaPrivateStorage(
        configuration.Storage.RootPath,
        configuration.Storage.TemporaryRootPath,
        (long)configuration.Limits.MinFreeStorageMiB * 1024 * 1024);
}
builder.Services.AddHostedService<WorkerHeartbeatService>();
builder.Services.AddHostedService<GenerationHeartbeatService>();
if (!string.IsNullOrWhiteSpace(configuration.Storage.RootPath)
    && !string.IsNullOrWhiteSpace(configuration.Storage.TemporaryRootPath))
    builder.Services.AddHostedService<DesignImportQueueService>();
if (!string.IsNullOrWhiteSpace(configuration.Storage.RootPath)
    && !string.IsNullOrWhiteSpace(configuration.Storage.TemporaryRootPath))
    builder.Services.AddHostedService<BatchQueueService>();
using var host = builder.Build();
await host.RunAsync();
