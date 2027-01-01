using Aw.Workshop.Core.HttpSurface;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Workshop.Core.Registration;

/// <summary>Registers the Workshop domain services.</summary>
public static class WorkshopCoreServiceCollectionExtensions
{
    /// <summary>Checks tool access and runs an approved HTTP request.</summary>
    /// <param name="services">The host registrations.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddWorkshopCore(this IServiceCollection services) => services
        .AddSingleton<IHttpSurfaceRunner, HttpSurfaceRunner>()
        .AddSingleton<WorkshopToolAuth>();
}
