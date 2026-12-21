using Docresa.Api.Controllers;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Documents;
using Docresa.Infrastructure.Storage;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddDocresaConfiguration();
builder.Services.AddDocresaDocumentValidation(Path.Combine(AppContext.BaseDirectory, "document-schema", "v1", "document.schema.json"));
var configuration = DocresaConfigurationLoader.LoadFromEnvironment();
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
app.MapControllers();
app.Run();

public partial class Program { }
