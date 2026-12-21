using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Docresa.Infrastructure.Configuration;

public static class DocresaConfigurationLoader
{
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static DocresaOptions LoadFromEnvironment()
    {
        var defaultPath = Environment.GetEnvironmentVariable("DOCRESA_DEFAULT_CONFIG_FILE")
            ?? Path.Combine(AppContext.BaseDirectory, "config", "docresa.example.json");

        return Load(
            defaultPath,
            Environment.GetEnvironmentVariable("DOCRESA_ENV_CONFIG_FILE"),
            Environment.GetEnvironmentVariable("DOCRESA_CONFIG_FILE"),
            Environment.GetEnvironmentVariable("DOCRESA_SECRETS_FILE"));
    }

    public static DocresaOptions Load(
        string defaultPath,
        string? environmentConfigPath = null,
        string? privateConfigPath = null,
        string? secretsPath = null)
    {
        JsonObject merged = ReadObject(defaultPath);

        foreach (var path in new[] { environmentConfigPath, privateConfigPath })
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            MergeInto(merged, ReadObject(path));
        }

        if (merged.Any(property => new[] { "Database", "Storage", "Identity", "Smtp" }
                .Contains(property.Key, StringComparer.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("Secret sections must be provided through DOCRESA_SECRETS_FILE.");
        }

        var options = merged.Deserialize<DocresaOptions>(StrictJson)
            ?? throw new InvalidDataException("Configuration could not be read as Docresa options.");

        if (!string.IsNullOrWhiteSpace(secretsPath))
        {
            var secrets = JsonSerializer.Deserialize<DocresaSecrets>(File.ReadAllText(secretsPath), StrictJson)
                ?? throw new InvalidDataException("The secrets file could not be read.");
            options.Database = secrets.Database;
            options.Storage = secrets.Storage;
            options.Identity = secrets.Identity;
            options.Smtp = secrets.Smtp;
        }

        return options;
    }

    private static JsonObject ReadObject(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("A required configuration file was not found.", path);
        }

        return JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new InvalidDataException("Configuration files must contain a JSON object.");
    }

    private static void MergeInto(JsonObject target, JsonObject source)
    {
        foreach (var property in source)
        {
            if (target[property.Key] is JsonObject targetChild && property.Value is JsonObject sourceChild)
            {
                MergeInto(targetChild, sourceChild);
            }
            else
            {
                target[property.Key] = property.Value?.DeepClone();
            }
        }
    }
}
