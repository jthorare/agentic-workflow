using Aw.Kernel.Services;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the boards (boards spec, D14): the open-PR board composer, the default boards a read makes and 'board create' (issue 5044), and the 'board-pr-sweep' service.</summary>
internal static class BoardsServiceCollectionExtensions
{
    /// <summary>Adds the composer and the sweep trigger.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddBoardSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IOpenPrHeads, ContextOpenPrIndex>().AddScoped<WorktreeEvents>().AddScoped<BoardWorktreeWatch>()   // issue 5328: the 'worktree.*' events the sweep reads its worktrees from
            .AddScoped<OpenPrBoardComposer>().AddScoped<IValidator<GetBoardsRequest>, AcceptAllValidator<GetBoardsRequest>>().AddQuery<GetBoardsRequest, GetBoardsResponse, GetBoardsService>().AddScoped<IOpenPrIndex, ContextOpenPrIndex>()
            .AddSingleton<DefaultBoardsSeen>().AddScoped<BoardRepos>().AddScoped<BoardWriter>().AddScoped<DefaultBoards>().AddScoped<IValidator<CreateBoardRequest>, AcceptAllValidator<CreateBoardRequest>>().AddCommand<CreateBoardRequest, CreateBoardResponse, CreateBoardService>()
            .AddScoped<IScheduledService, BoardPrSweepService>().AddSingleton(BoardPrSweepService.BuiltIn);   // 'board-pr-sweep' (D14): a closed PR's bound worktrees turn reclaimable
    }
}
