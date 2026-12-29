using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Workshop;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>Registers the workshop adapters (issue 7047).</summary>
internal static class WorkshopInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the reader of the repo's file and the store of the approvals.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddWorkshopInfrastructure(this IServiceCollection services) => services
        .AddSingleton<IWorkshopFiles, FileWorkshopFiles>()
        .AddSingleton<IWorkshopDrafts, FileWorkshopDrafts>()
        .AddSingleton<IWorkshopApprovals>(static sp => new FileWorkshopApprovals(sp.GetRequiredService<ISindriHome>().Path));
}
