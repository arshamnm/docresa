using Docresa.Infrastructure.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Docresa.UnitTests.Configuration;

public sealed class DocresaConfigurationTests
{
    private static string DefaultConfigPath => Path.Combine(AppContext.BaseDirectory, "config", "docresa.example.json");

    [Fact]
    public void Loads_checked_in_safe_defaults()
    {
        var options = DocresaConfigurationLoader.Load(DefaultConfigPath);

        Assert.Equal("phase1-v1", options.ConfigVersion);
        Assert.Equal("Asia/Tehran", options.Site.DisplayTimeZone);
        Assert.True(options.Accounts.RegistrationEnabled);
        Assert.False(options.Accounts.RecoveryEnabled);
        Assert.Equal(500, options.Limits.MaxRows);
        Assert.Equal(150, options.Output.DefaultDpi);
        Assert.Empty(options.Database.ConnectionString);
        Assert.Empty(options.Smtp.Password);
    }

    [Fact]
    public void Applies_nested_configuration_overrides_in_order()
    {
        using var files = new TemporaryConfigFiles();
        var environmentFile = files.Write("environment.json", """{"Limits":{"MaxRows":250},"Output":{"JpegQuality":88}}""");
        var privateFile = files.Write("private.json", """{"Limits":{"MaxRows":100}}""");

        var options = DocresaConfigurationLoader.Load(DefaultConfigPath, environmentFile, privateFile);

        Assert.Equal(100, options.Limits.MaxRows);
        Assert.Equal(88, options.Output.JpegQuality);
        Assert.Equal(100, options.Limits.MaxColumns);
    }

    [Fact]
    public void Rejects_unknown_keys_in_non_secret_configuration()
    {
        using var files = new TemporaryConfigFiles();
        var overrideFile = files.Write("unknown.json", """{"StoragePath":"/tmp/unsafe"}""");

        Assert.Throws<System.Text.Json.JsonException>(() => DocresaConfigurationLoader.Load(DefaultConfigPath, overrideFile));
    }

    [Fact]
    public void Rejects_secret_sections_in_non_secret_configuration()
    {
        using var files = new TemporaryConfigFiles();
        var overrideFile = files.Write("private.json", """{"Database":{"ConnectionString":"Host=localhost"}}""");

        var error = Assert.Throws<InvalidDataException>(() => DocresaConfigurationLoader.Load(DefaultConfigPath, privateConfigPath: overrideFile));
        Assert.Contains("DOCRESA_SECRETS_FILE", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_unknown_keys_in_secrets_file()
    {
        using var files = new TemporaryConfigFiles();
        var secretsFile = files.Write("secrets.json", """{"Database":{"ConnectionString":"Host=localhost"},"Extra":"not allowed"}""");

        Assert.Throws<System.Text.Json.JsonException>(() => DocresaConfigurationLoader.Load(DefaultConfigPath, secretsPath: secretsFile));
    }

    [Fact]
    public void Rejects_invalid_worker_lease_configuration()
    {
        using var files = new TemporaryConfigFiles();
        var overrideFile = files.Write("invalid.json", """{"Worker":{"HeartbeatSeconds":60}}""");
        var options = DocresaConfigurationLoader.Load(DefaultConfigPath, overrideFile);
        var result = new DocresaOptionsValidator(new TestHostEnvironment()).Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), error => error.Contains("HeartbeatSeconds", StringComparison.Ordinal));
    }

    [Fact]
    public void Requires_complete_database_storage_and_keyring_in_production()
    {
        var options = DocresaConfigurationLoader.Load(DefaultConfigPath);
        var result = new DocresaOptionsValidator(new TestHostEnvironment(Environments.Production)).Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        var failures = result.Failures ?? Array.Empty<string>();
        Assert.Contains(failures, error => error.Contains("Database.ConnectionString", StringComparison.Ordinal));
        Assert.Contains(failures, error => error.Contains("Storage.RootPath", StringComparison.Ordinal));
        Assert.Contains(failures, error => error.Contains("Storage.TemporaryRootPath", StringComparison.Ordinal));
        Assert.Contains(failures, error => error.Contains("Identity.KeyRingPath", StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_public_beta_without_confirmation_and_recovery()
    {
        using var files = new TemporaryConfigFiles();
        var overrideFile = files.Write("public-beta.json", """{"Accounts":{"PublicBeta":true}}""");
        var options = DocresaConfigurationLoader.Load(DefaultConfigPath, overrideFile);
        var result = new DocresaOptionsValidator(new TestHostEnvironment(Environments.Production)).Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), error => error.Contains("Accounts.PublicBeta", StringComparison.Ordinal));
        Assert.Contains(result.Failures ?? Array.Empty<string>(), error => error.Contains("Complete SMTP settings", StringComparison.Ordinal));
    }

    [Fact]
    public void Development_confirmation_and_recovery_require_an_external_file_sink()
    {
        var options = DocresaConfigurationLoader.Load(DefaultConfigPath);
        options.Accounts.RequireConfirmedEmail = true;
        options.Accounts.RecoveryEnabled = true;
        var validator = new DocresaOptionsValidator(new TestHostEnvironment());

        var missingSink = validator.Validate(Options.DefaultName, options);
        Assert.False(missingSink.Succeeded);
        Assert.Contains(missingSink.Failures ?? Array.Empty<string>(), error => error.Contains("Development confirmation and recovery", StringComparison.Ordinal));

        options.Smtp.DevelopmentSinkPath = Path.Combine(Path.GetTempPath(), "docresa-mail-test");
        var externalSink = validator.Validate(Options.DefaultName, options);
        Assert.True(externalSink.Succeeded);
    }

    private sealed class TemporaryConfigFiles : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"docresa-config-tests-{Guid.NewGuid():N}");

        public TemporaryConfigFiles() => Directory.CreateDirectory(_path);

        public string Write(string name, string content)
        {
            var path = Path.Combine(_path, name);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose() => Directory.Delete(_path, recursive: true);
    }

    private sealed class TestHostEnvironment(string environmentName = "Development") : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Docresa.UnitTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
