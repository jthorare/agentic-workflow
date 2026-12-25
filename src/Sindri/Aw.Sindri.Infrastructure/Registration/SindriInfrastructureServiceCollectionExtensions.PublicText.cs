using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>What the check for public text reads.</summary>
public static partial class SindriInfrastructureServiceCollectionExtensions
{
    private static IServiceCollection AddPublicText(this IServiceCollection services) => services
            .AddSingleton<Core.PublicText.IPublicFiles, PublicText.PublicFiles>()
            .AddSingleton<Core.PublicText.IPublicRepository, PublicText.GitPublicRepository>()
            .AddSingleton<Core.PublicText.IPrivateNamesSource, PublicText.LocalPrivateNames>();
}
