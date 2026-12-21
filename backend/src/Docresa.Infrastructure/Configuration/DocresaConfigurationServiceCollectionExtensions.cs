using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Docresa.Infrastructure.Configuration;

public static class DocresaConfigurationServiceCollectionExtensions
{
    public static IServiceCollection AddDocresaConfiguration(this IServiceCollection services)
    {
        var loaded = DocresaConfigurationLoader.LoadFromEnvironment();
        services.AddSingleton(loaded);
        services.AddSingleton<IValidateOptions<DocresaOptions>, DocresaOptionsValidator>();
        services.AddOptions<DocresaOptions>()
            .Configure(options => options.CopyFrom(loaded))
            .ValidateOnStart();
        return services;
    }
}
