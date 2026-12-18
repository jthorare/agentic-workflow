using Aw.Kernel.Services;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.BindAgent;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.FocusRexSession;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the boards (boards spec, D14): the open-PR board composer, the default boards a read makes and 'board create' (issue 5044), the 'board-pr-sweep' service, Open in Rex and agent_bind (D6).</summary>
internal static class BoardsServiceCollectionExtensions
{
    /// <summary>Adds the composer, the sweep trigger, FocusRexSession and BindAgent behind the command chain.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddBoardSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IOpenPrHeads, ContextOpenPrIndex>().AddScoped<WorktreeEvents>().AddScoped<BoardWorktreeWatch>()   // issue 5328: the 'worktree.*' events the sweep reads its worktrees from
            .AddScoped<OpenPrBoardComposer>().AddScoped<IValidator<GetBoardsRequest>, AcceptAllValidator<GetBoardsRequest>>().AddQuery<GetBoardsRequest, GetBoardsResponse, GetBoardsService>().AddScoped<IOpenPrIndex, ContextOpenPrIndex>()
            .AddScoped<IValidator<FocusRexSessionRequest>, FocusRexSessionValidator>().AddCommand<FocusRexSessionRequest, FocusRexSessionResponse, FocusRexSessionService>()
            .AddScoped<RexBlockSessions>().AddScoped<IValidator<BindAgentRequest>, BindAgentValidator>().AddCommand<BindAgentRequest, BindAgentResponse, BindAgentService>()
            .AddSingleton<DefaultBoardsSeen>().AddScoped<BoardRepos>().AddScoped<BoardWriter>().AddScoped<DefaultBoards>().AddScoped<IValidator<CreateBoardRequest>, AcceptAllValidator<CreateBoardRequest>>().AddCommand<CreateBoardRequest, CreateBoardResponse, CreateBoardService>()
            .AddScoped<BoardWallCollector>().AddScoped<BoardWallAudit>().AddScoped<IValidator<SyncRexWallRequest>, AcceptAllValidator<SyncRexWallRequest>>().AddCommand<SyncRexWallRequest, SyncRexWallResponse, SyncRexWallService>()
            .AddScoped<IScheduledService, BoardPrSweepService>().AddSingleton(BoardPrSweepService.BuiltIn);   // 'board-pr-sweep' (D14): a closed PR's bound worktrees turn reclaimable
    }
}
