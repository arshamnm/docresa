using Docresa.Api.Controllers;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddDocresaConfiguration();
var configuration = DocresaConfigurationLoader.LoadFromEnvironment();
if (!string.IsNullOrWhiteSpace(configuration.Database.ConnectionString))
{
    builder.Services.AddDocresaPersistence(configuration.Database.ConnectionString);
}
var app = builder.Build();
app.MapControllers();
app.Run();

public partial class Program { }
