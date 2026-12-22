using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Docresa.Infrastructure.Configuration;

public sealed partial class DocresaOptionsValidator(IHostEnvironment environment) : IValidateOptions<DocresaOptions>
{
    public ValidateOptionsResult Validate(string? name, DocresaOptions options)
    {
        var errors = new List<string>();

        if (options.Site is null || options.Accounts is null || options.Processing is null
            || options.Limits is null || options.Worker is null || options.Retention is null || options.Output is null
            || options.Database is null || options.Storage is null || options.Identity is null || options.Smtp is null)
        {
            return ValidateOptionsResult.Fail("Configuration sections cannot be null.");
        }

        if (string.IsNullOrWhiteSpace(options.ConfigVersion) || options.ConfigVersion.Length > 64)
        {
            errors.Add("ConfigVersion must contain 1 to 64 characters.");
        }

        if (!Uri.TryCreate(options.Site.PublicOrigin, UriKind.Absolute, out var origin)
            || (origin.Scheme != Uri.UriSchemeHttps && origin.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(origin.UserInfo)
            || (origin.AbsolutePath != "/" && !string.IsNullOrEmpty(origin.AbsolutePath))
            || !string.IsNullOrEmpty(origin.Query)
            || !string.IsNullOrEmpty(origin.Fragment))
        {
            errors.Add("Site.PublicOrigin must be an absolute HTTP(S) origin without credentials, path, query, or fragment.");
        }
        else if (!environment.IsDevelopment() && origin.Scheme != Uri.UriSchemeHttps)
        {
            errors.Add("Site.PublicOrigin must use HTTPS in Production.");
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(options.Site.DisplayTimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            errors.Add("Site.DisplayTimeZone must name a time zone available on this host.");
        }
        catch (InvalidTimeZoneException)
        {
            errors.Add("Site.DisplayTimeZone is invalid on this host.");
        }

        CheckPositive(options.Limits, "Limits", errors);
        CheckPositive(options.Worker, "Worker", errors);
        CheckPositive(options.Retention, "Retention", errors);

        if (options.Worker.HeartbeatSeconds >= options.Worker.LeaseSeconds)
        {
            errors.Add("Worker.HeartbeatSeconds must be less than Worker.LeaseSeconds.");
        }

        if (options.Limits.MaxGroupDepth > options.Limits.MaxElements)
        {
            errors.Add("Limits.MaxGroupDepth cannot exceed Limits.MaxElements.");
        }

        if (options.Output.AllowedDpi is null
            || options.Output.AllowedDpi.Count == 0
            || options.Output.AllowedDpi.Any(value => value <= 0)
            || options.Output.AllowedDpi.Distinct().Count() != options.Output.AllowedDpi.Count
            || !options.Output.AllowedDpi.Contains(options.Output.DefaultDpi))
        {
            errors.Add("Output.AllowedDpi must contain distinct positive values and include Output.DefaultDpi.");
        }

        if (options.Output.JpegQuality is < 1 or > 100 || !HexColorRegex().IsMatch(options.Output.JpegBackground))
        {
            errors.Add("Output JPEG quality must be 1–100 and background must be a six-digit hex color.");
        }

        if (!environment.IsDevelopment())
        {
            if (options.Accounts.PublicBeta
                && (!options.Accounts.RegistrationEnabled
                    || !options.Accounts.RequireConfirmedEmail
                    || !options.Accounts.RecoveryEnabled))
            {
                errors.Add("Accounts.PublicBeta requires registration, confirmed email, and recovery to be enabled outside Development.");
            }

            if (string.IsNullOrWhiteSpace(options.Database.ConnectionString))
            {
                errors.Add("Database.ConnectionString is required in Production.");
            }

            if (string.IsNullOrWhiteSpace(options.Storage.RootPath))
            {
                errors.Add("Storage.RootPath is required in Production.");
            }

            if (string.IsNullOrWhiteSpace(options.Storage.TemporaryRootPath))
            {
                errors.Add("Storage.TemporaryRootPath is required in Production.");
            }
            else if (!Path.IsPathFullyQualified(options.Storage.TemporaryRootPath))
            {
                errors.Add("Storage.TemporaryRootPath must be absolute in Production.");
            }

            if (!string.IsNullOrWhiteSpace(options.Storage.RootPath) && !Path.IsPathFullyQualified(options.Storage.RootPath))
            {
                errors.Add("Storage.RootPath must be absolute in Production.");
            }
            else if (Path.IsPathFullyQualified(options.Storage.RootPath)
                && Path.IsPathFullyQualified(options.Storage.TemporaryRootPath))
            {
                var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Storage.RootPath));
                var temporary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Storage.TemporaryRootPath));
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (root.Equals(temporary, comparison)
                    || root.StartsWith(temporary + Path.DirectorySeparatorChar, comparison)
                    || temporary.StartsWith(root + Path.DirectorySeparatorChar, comparison))
                {
                    errors.Add("Storage.RootPath and Storage.TemporaryRootPath must be separate.");
                }
            }

            if (string.IsNullOrWhiteSpace(options.Identity.KeyRingPath))
            {
                errors.Add("Identity.KeyRingPath is required in Production.");
            }
            else if (!Path.IsPathFullyQualified(options.Identity.KeyRingPath))
            {
                errors.Add("Identity.KeyRingPath must be absolute in Production.");
            }

            if (string.IsNullOrWhiteSpace(options.Identity.KeyEncryptionCertificatePath)
                || string.IsNullOrWhiteSpace(options.Identity.KeyEncryptionCertificatePassword))
            {
                errors.Add("Identity key encryption certificate path and password are required in Production.");
            }
            else if (!Path.IsPathFullyQualified(options.Identity.KeyEncryptionCertificatePath))
            {
                errors.Add("Identity.KeyEncryptionCertificatePath must be absolute in Production.");
            }

            if (options.Accounts.PublicBeta || options.Accounts.RequireConfirmedEmail || options.Accounts.RecoveryEnabled)
            {
                if (string.IsNullOrWhiteSpace(options.Smtp.Host)
                    || options.Smtp.Port is < 1 or > 65535
                    || string.IsNullOrWhiteSpace(options.Smtp.Username)
                    || string.IsNullOrWhiteSpace(options.Smtp.Password)
                    || !MailAddress.TryCreate(options.Smtp.FromAddress, out _))
                {
                    errors.Add("Complete SMTP settings are required when Production email confirmation or recovery is enabled.");
                }
            }
        }
        else if ((options.Accounts.RequireConfirmedEmail || options.Accounts.RecoveryEnabled)
            && (string.IsNullOrWhiteSpace(options.Smtp.DevelopmentSinkPath)
                || !Path.IsPathFullyQualified(options.Smtp.DevelopmentSinkPath)
                || IsWithin(options.Smtp.DevelopmentSinkPath, environment.ContentRootPath)))
        {
            errors.Add("Development confirmation and recovery require an absolute SMTP sink path outside the application directory.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static bool IsWithin(string path, string directory)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var fullDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return fullPath.Equals(fullDirectory, comparison)
            || fullPath.StartsWith(fullDirectory + Path.DirectorySeparatorChar, comparison);
    }

    private static void CheckPositive(object section, string sectionName, ICollection<string> errors)
    {
        foreach (var property in section.GetType().GetProperties())
        {
            if (property.PropertyType == typeof(int) && (int)(property.GetValue(section) ?? 0) <= 0)
            {
                errors.Add($"{sectionName}.{property.Name} must be greater than zero.");
            }
        }
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex HexColorRegex();
}
