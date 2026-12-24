using Aw.Sindri.Core.Reviews.Recheck;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features.Recheck;

/// <summary>
/// Registers the recheck gate (issue 5222, PR 14). The host calls it together with the adapters for <see cref="IRecheckSlots"/>
/// and <see cref="IRecheckCards"/>; without it, a fenced readiness read is refused with SND-RECHECK-005.
/// </summary>
public static class RecheckServiceCollectionExtensions
{
    /// <summary>Adds the recheck gate.</summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddSindriRecheck(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddScoped<IRecheckGate, RecheckGate>();
    }
}
