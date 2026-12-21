using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDocresaConfiguration();
var configuration = DocresaConfigurationLoader.LoadFromEnvironment();
builder.Services.AddDocresaPersistence(configuration.Database.ConnectionString);
builder.Services.AddHostedService<WorkerHeartbeatService>();
using var host = builder.Build();
await host.RunAsync();
