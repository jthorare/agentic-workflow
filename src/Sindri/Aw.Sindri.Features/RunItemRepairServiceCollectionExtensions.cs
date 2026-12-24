using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.CreateItem;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the engine's singleton <see cref="IRunItemRepair"/> (#2588).</summary>
internal static class RunItemRepairServiceCollectionExtensions
{
    /// <summary>Adds the singleton <see cref="IRunItemRepair"/>: each call runs the scoped <see cref="RunItemRepair"/> in its own scope.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddRunItemRepair(this IServiceCollection services) => services
        .AddSingleton<IRunItemRepair>(static sp =>
        {
            var scopes = sp.GetRequiredService<IServiceScopeFactory>();
            return new ScopedRunItemRepair(async work =>
            {
                var scope = scopes.CreateAsyncScope();
                await using (scope.ConfigureAwait(false))
                {
                    return await work(scope.ServiceProvider.GetRequiredService<RunItemRepair>()).ConfigureAwait(false);
                }
            });
        });
}
