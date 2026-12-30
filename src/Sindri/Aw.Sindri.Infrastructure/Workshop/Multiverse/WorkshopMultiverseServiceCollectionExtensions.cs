using Aw.Sindri.Core.Workshop.Multiverse;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Workshop.Multiverse;

/// <summary>DI registration for the workshop Multiverse semantic replay infrastructure.</summary>
public static class WorkshopMultiverseServiceCollectionExtensions
{
    /// <summary>Registers the Multiverse world driver and replay coordinator.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddWorkshopMultiverseInfrastructure(this IServiceCollection services) =>
        services
            .AddSingleton<IMultiverseWorldDriver, ScriptedMultiverseWorldDriver>()
            .AddTransient<MultiverseReplayCoordinator>();
}
