using Aw.Workshop.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Workshop.Features;

/// <summary>Registers Workshop use cases independently of the host command pipeline.</summary>
public static class WorkshopFeaturesServiceCollectionExtensions
{
    /// <summary>Starts a checkout using exactly the steps a person approved.</summary>
    /// <param name="services">The host registrations.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddWorkshop(this IServiceCollection services) => services
        .AddScoped<IWorkshopStarts, WorkshopStarts>();
}
