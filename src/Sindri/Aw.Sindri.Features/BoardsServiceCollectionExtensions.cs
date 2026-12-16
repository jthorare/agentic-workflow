using Aw.Kernel.Services;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.FocusRexSession;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the boards' read side (boards spec, D14): the open-PR board composer and the 'board-pr-sweep' service, and Open in Rex (D6).</summary>
internal static class BoardsServiceCollectionExtensions
{
    /// <summary>Adds the composer, the sweep trigger and FocusRexSession behind the command chain.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddBoardSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<OpenPrBoardComposer>().AddScoped<IValidator<GetBoardsRequest>, AcceptAllValidator<GetBoardsRequest>>().AddQuery<GetBoardsRequest, GetBoardsResponse, GetBoardsService>().AddScoped<IOpenPrIndex, ContextOpenPrIndex>()
            .AddScoped<IValidator<FocusRexSessionRequest>, FocusRexSessionValidator>().AddCommand<FocusRexSessionRequest, FocusRexSessionResponse, FocusRexSessionService>()
            .AddScoped<IScheduledService, BoardPrSweepService>().AddSingleton(BoardPrSweepService.BuiltIn);   // 'board-pr-sweep' (D14): a closed PR's bound worktrees turn reclaimable
    }
}
