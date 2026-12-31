using Microsoft.Extensions.DependencyInjection;

namespace Aw.Hooks.Core;

/// <summary>Registers pure domain services for 'Aw.Hooks.Core'.</summary>
public static class HooksCoreServiceCollectionExtensions
{
    /// <summary>Registers 'Aw.Hooks.Core' services.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddHooksCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
