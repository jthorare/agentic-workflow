using Aw.Kernel.Services;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.DeliverDigest;
using Aw.Sindri.Features.GetDigest;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the daily digest (issue 5255): the built-in service that writes it, and the read.</summary>
internal static class DigestServiceCollectionExtensions
{
    /// <summary>Adds the 'digest' service, what it reads, and GetDigest behind the query chain.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddDigestSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IValidator<GetDigestRequest>, AcceptAllValidator<GetDigestRequest>>().AddQuery<GetDigestRequest, GetDigestResponse, GetDigestService>()
            .AddScoped<DigestReads>()
            .AddScoped<IScheduledService, DigestService>().AddSingleton(DigestService.BuiltIn);   // 'digest': idle until the profile's 'digest.enabled'
    }
}
