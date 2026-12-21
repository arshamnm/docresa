using Microsoft.Extensions.DependencyInjection;

namespace Docresa.Infrastructure.Documents;

public static class DocresaDocumentValidationExtensions
{
    public static IServiceCollection AddDocresaDocumentValidation(this IServiceCollection services, string schemaPath)
    {
        if (!File.Exists(schemaPath)) throw new FileNotFoundException("The document v1 schema file is missing.", schemaPath);
        var schemaText = File.ReadAllText(schemaPath);
        services.AddSingleton(new DocumentV1Validator(schemaText));
        return services;
    }
}
