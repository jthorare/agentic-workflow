using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Boards;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the boards' read side (boards spec, D14): the open-PR board composer and the 'board-pr-sweep' service.</summary>
internal static class BoardsServiceCollectionExtensions
{
    /// <summary>Adds the composer and the sweep trigger.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddBoardSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<OpenPrBoardComposer>().AddScoped<IOpenPrIndex, ContextOpenPrIndex>()
            .AddScoped<IScheduledService, BoardPrSweepService>().AddSingleton(BoardPrSweepService.BuiltIn);   // 'board-pr-sweep' (D14): a closed PR's bound worktrees turn reclaimable
    }
}
