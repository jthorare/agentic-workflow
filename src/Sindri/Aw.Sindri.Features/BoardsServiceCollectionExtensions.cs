using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the boards (boards spec, D14): the open-PR board composer, the default boards a read makes and 'board create' (issue 5044), the card writer and its four slices (issue 5247), the card automation gate with hands-off and the owner's move (REQ-9), and the 'board-pr-sweep' service.</summary>
internal static class BoardsServiceCollectionExtensions
{
    /// <summary>Adds the composer and the sweep trigger.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddBoardSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<OpenPrBoardComposer>().AddScoped<IValidator<GetBoardsRequest>, AcceptAllValidator<GetBoardsRequest>>().AddQuery<GetBoardsRequest, GetBoardsResponse, GetBoardsService>().AddScoped<IOpenPrIndex, ContextOpenPrIndex>()
            .AddSingleton<DefaultBoardsSeen>().AddScoped<BoardRepos>().AddScoped<BoardWriter>().AddScoped<DefaultBoards>().AddScoped<IValidator<CreateBoardRequest>, AcceptAllValidator<CreateBoardRequest>>().AddCommand<CreateBoardRequest, CreateBoardResponse, CreateBoardService>()
            .AddScoped<BoardRevertWatch>().AddScoped<IBoardCards, BoardCards>()   // the one card writer (issue 5247), also the in-process port
            .AddScoped<IValidator<UpsertBoardCardRequest>, AcceptAllValidator<UpsertBoardCardRequest>>().AddCommand<UpsertBoardCardRequest, BoardCardResponse, UpsertBoardCardService>()
            .AddScoped<IValidator<LinkBoardCardRequest>, AcceptAllValidator<LinkBoardCardRequest>>().AddCommand<LinkBoardCardRequest, BoardCardResponse, LinkBoardCardService>()
            .AddScoped<IValidator<ReopenBoardCardRequest>, AcceptAllValidator<ReopenBoardCardRequest>>().AddCommand<ReopenBoardCardRequest, BoardCardResponse, ReopenBoardCardService>()
            .AddSingleton<ICardAutomationGate, CardAutomationGate>()   // the per-card lock (REQ-9): one for the process, so every start, move and hands-off write meets on it
            .AddScoped<ICardRuns, CardRunsPort>().AddScoped<BoardCardRunStop>().AddScoped<BoardHandsOffSweep>()
            .AddScoped<IValidator<SetBoardCardHandsOffRequest>, AcceptAllValidator<SetBoardCardHandsOffRequest>>().AddCommand<SetBoardCardHandsOffRequest, BoardCardHandsOffResponse, SetBoardCardHandsOffService>()
            .AddScoped<IValidator<MoveBoardCardRequest>, AcceptAllValidator<MoveBoardCardRequest>>().AddCommand<MoveBoardCardRequest, BoardCardResponse, MoveBoardCardService>()
            .AddScoped<IValidator<GetBoardCardRequest>, AcceptAllValidator<GetBoardCardRequest>>().AddQuery<GetBoardCardRequest, GetBoardCardResponse, GetBoardCardService>()
            .AddScoped<LinearStateMover>().AddSingleton<ILinearStatePort>(static sp => new ScopedLinearStatePort((move, ct) => MoveScoped(sp, move, ct)))   // 'linear_move_state' (REQ-9, REQ-10)
            .AddScoped<IScheduledService, BoardPrSweepService>().AddSingleton(BoardPrSweepService.BuiltIn);   // 'board-pr-sweep' (D14): a closed PR's bound worktrees turn reclaimable
    }

    private static async ValueTask<Result<LinearStateMoved>> MoveScoped(IServiceProvider provider, LinearStateMove move, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<LinearStateMover>().Move(move, cancellationToken).ConfigureAwait(false);
        }
    }
}
