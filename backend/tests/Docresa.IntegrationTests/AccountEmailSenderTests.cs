using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class AccountEmailSenderTests
{
    [Fact]
    public async Task Development_sink_writes_restricted_message_outside_the_application_directory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"docresa-mail-test-{Guid.NewGuid():N}");
        var appRoot = Path.Combine(root, "app");
        var sink = Path.Combine(root, "mail");
        Directory.CreateDirectory(appRoot);
        try
        {
            var sender = new AccountEmailSender(
                new DocresaOptions { Smtp = new SmtpSecrets { DevelopmentSinkPath = sink } },
                new TestEnvironment(appRoot));
            await sender.SendAsync("test@example.test", "پیام آزمایشی", "پیوند آزمایشی");

            var file = Assert.Single(Directory.GetFiles(sink, "*.eml"));
            var message = await File.ReadAllTextAsync(file);
            Assert.Contains("To: test@example.test", message, StringComparison.Ordinal);
            Assert.Contains("پیوند آزمایشی", message, StringComparison.Ordinal);
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(sink));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Development_sink_rejects_paths_inside_the_application_directory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"docresa-mail-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var sender = new AccountEmailSender(
                new DocresaOptions { Smtp = new SmtpSecrets { DevelopmentSinkPath = Path.Combine(root, "mail") } },
                new TestEnvironment(root));
            await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync("test@example.test", "subject", "body"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class TestEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Docresa.IntegrationTests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
