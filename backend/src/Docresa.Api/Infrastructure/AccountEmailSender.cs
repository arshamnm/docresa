using System.Net;
using System.Net.Mail;
using System.Text;
using Docresa.Infrastructure.Configuration;
using Microsoft.Extensions.Hosting;

namespace Docresa.Api.Infrastructure;

public interface IAccountEmailSender
{
    Task SendAsync(string address, string subject, string body, CancellationToken cancellationToken = default);
}

public sealed class AccountEmailSender(DocresaOptions options, IHostEnvironment environment) : IAccountEmailSender
{
    public async Task SendAsync(string address, string subject, string body, CancellationToken cancellationToken = default)
    {
        if (environment.IsDevelopment())
        {
            await WriteDevelopmentMessageAsync(address, subject, body, cancellationToken);
            return;
        }

        using var message = new MailMessage(options.Smtp.FromAddress, address, subject, body)
        {
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        using var client = new SmtpClient(options.Smtp.Host, options.Smtp.Port)
        {
            EnableSsl = true,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(options.Smtp.Username, options.Smtp.Password),
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        await client.SendMailAsync(message, cancellationToken);
    }

    private async Task WriteDevelopmentMessageAsync(string address, string subject, string body, CancellationToken cancellationToken)
    {
        var sink = options.Smtp.DevelopmentSinkPath;
        if (string.IsNullOrWhiteSpace(sink) || !Path.IsPathFullyQualified(sink))
            throw new InvalidOperationException("Development account email requires an absolute Smtp.DevelopmentSinkPath outside the application directory.");

        var fullSink = Path.GetFullPath(sink);
        var relativeToApp = Path.GetRelativePath(environment.ContentRootPath, fullSink);
        if (!relativeToApp.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relativeToApp))
            throw new InvalidOperationException("The Development email sink must be outside the application directory.");

        Directory.CreateDirectory(fullSink);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(fullSink, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var file = Path.Combine(fullSink, $"{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.eml");
        var content = $"To: {address}\nSubject: {subject}\nContent-Type: text/plain; charset=utf-8\n\n{body}\n";
        await File.WriteAllTextAsync(file, content, new UTF8Encoding(false), cancellationToken);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}
