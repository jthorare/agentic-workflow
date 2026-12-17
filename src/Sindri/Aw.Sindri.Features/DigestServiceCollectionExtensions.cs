using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.DeliverDigest;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the daily digest (issue 5255): the built-in service that writes it.</summary>
internal static class DigestServiceCollectionExtensions
{
    /// <summary>Adds the 'digest' service and what it reads.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddDigestSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<DigestReads>()
            .AddScoped<IScheduledService, DigestService>().AddSingleton(DigestService.BuiltIn);   // 'digest': idle until the profile's 'digest.enabled'
    }
}
