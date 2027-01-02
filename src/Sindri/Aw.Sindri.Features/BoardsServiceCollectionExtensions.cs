using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.PrCheckout;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features;

/// <summary>Registers the boards (boards spec, D14): the open-PR board composer, the default boards a read makes and 'board create' (issue 5044), the card writer and its four slices (issue 5247), the card automation gate with hands-off and the owner's move (REQ-9), column-to-workflow bindings (issue 5248), the 'linear_move_state' and 'board_settle' ports (REQ-10), the 'board-pr-sweep' service, Open in Rex and agent_bind (D6).</summary>
internal static class BoardsServiceCollectionExtensions
{
    /// <summary>Adds the composer, the sweep trigger, FocusRexSession and BindAgent behind the command chain.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddBoardSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<CommandGateLock>();
        services.TryAddSingleton<ICommandGate, CommandGateAccess>();
        return services
            .AddSindriFeaturesGenerated()
            .AddScoped<BoardReplyHistory>()
            .AddSingleton<TerminalInputTimes>()
            .AddScoped<IBoardBindingSync>(static sp => sp.GetRequiredService<BoardBindings>())
            .AddScoped<IBoardBindingDispatcher>(static sp => sp.GetRequiredService<BoardBindingDispatcher>())
            .AddSingleton<IBoardRunOutcomes>(static sp =>
                new ScopedBoardRunOutcomes((run, ct) => SettleRunScoped(sp, run, ct), ct => SettleEndedScoped(sp, ct)))
            .AddScoped<ICardWakeDelivery>(sp => sp.GetRequiredService<CardWakeDelivery>())
            .AddScoped<CardSeats>()
            .AddScoped<ICardSeats>(static sp =>
                new CardSeatChoices(sp.GetRequiredService<CardSeats>(), sp.GetRequiredService<IAgentCatalog>(), sp.GetRequiredService<IStartChecks>(),
                    sp.GetRequiredService<IApprovedProfile>()))
            // 'board_card_merge'
            .AddSingleton<IBoardMergePort>(static sp =>
                new ScopedBoardMergePort((merge, ct) => InBoardScope(sp, (WorkflowBoardCardMerger merger) => merger.Merge(merge, ct))))
            .AddSingleton<IBoardWritePort>(static sp =>
                new ScopedBoardWritePort((b, ct) =>
                    InBoardScope(sp, (WorkflowBoardWriter writer) => writer.CreateBoard(b, ct)), (c, ct) =>
                        UpsertCardScoped(sp, c, ct), (l, ct) =>
                            LinkCardScoped(sp, l, ct), (m, ct) => InBoardScope(sp, (WorkflowBoardWriter writer) => writer.MoveCard(m, ct))))
            .AddSingleton<ICardAgentLinks>(static sp =>
                new CardAgentLinks(sp.GetRequiredService<IBoardWritePort>(), (checkout, ct) =>
                    RepoOfScoped(sp, checkout, ct), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<CardAgentLinks>>()))
            .AddTrackerPorts()
            .AddCollisionRadarAndSweep();
    }

    /// <summary>The settle and Linear state ports, then the Linear sync and its service, which registers before the collision radar.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    private static IServiceCollection AddTrackerPorts(this IServiceCollection services) =>
        services
            .AddScoped<BoardSettleAuthority>()
            .AddScoped<BoardSettleLookup>()
            .AddScoped<WorktreeAgents>()
            .AddScoped<CardRunWorktrees>()
            .AddScoped<BoardSettleWorktrees>()
            .AddScoped<EndedRunList>()
            .AddScoped<EndedRunChecks>()
            .AddScoped<EndedRunTrees>()
            .AddSingleton<EndedRunKept>()
            .AddScoped<BoardSettler>()
            // 'board_settle' (REQ-10)
            .AddSingleton<IBoardSettlePort>(static sp =>
                new ScopedBoardSettlePort((run, card, ct) => SettleScoped(sp, run, card, ct), (run, pr, ct) => SettleByPrScoped(sp, run, pr, ct)))
            // a card never has two agents (issue 6086)
            .AddScoped<CardOwnAgents>()
            .AddSingleton<CardSwitchWarnings>()
            .AddScoped<CardSwitchSeat>()
            .AddScoped<CardSwitchStop>()
            .AddScoped<CardHandoff>()
            .AddScoped<CardSwitchAuto>()
            .AddScoped<CardAgentSwitch>()
            .AddSingleton<CardStepSeats>()
            .AddScoped<CardSeatHolder>()
            .AddScoped<CardAgentRest>()
            .AddScoped<CardOwnAgentStop>()
            .AddScoped<CardStepSeat>()
            .AddSingleton<ICardStepSeat>(static sp =>
                new ScopedCardStepSeat((run, step, held, ct) =>
                    InBoardScope(sp, (CardStepSeat seat) =>
                        held ? seat.ClaimHeld(run, step, ct) : seat.Claim(run, step, ct)), sp.GetRequiredService<CardStepSeats>()))
            // 'board_card_wake' (issue 5979)
            .AddSingleton<BoardBaseChecks>()
            .AddScoped<BoardMainRed>()
            .AddScoped<BoardWakeRuns>()
            .AddScoped<BoardWakeMessenger>()
            .AddScoped<BoardCardWaker>()
            .AddSingleton<IBoardWakePort>(static sp => new ScopedBoardWakePort((ask, ct) => InBoardScope(sp, (BoardCardWaker waker) => waker.Wake(ask, ct))))
            // 'open_draft_pr' (issue 6266)
            .AddScoped<ICardPullNames, CardPullNames>()
            .AddScoped<PullCheckoutPort>()
            .AddSingleton<IPullCheckoutPort>(static sp => new ScopedPullCheckoutPort(call => InBoardScope(sp, (PullCheckoutPort port) => call(port))))
            .AddScoped<DraftPullPublisher>()
            .AddScoped<CardPullShown>()
            .AddScoped<CardBranches>()
            .AddScoped<BranchPulls>()
            .AddScoped<CardBranchPulls>()
            .AddScoped(static sp => ActivatorUtilities.CreateInstance<CardDraftPull>(sp, sp.GetRequiredService<DraftPullPublisher>()))
            .AddSingleton<IDraftPullPort>(static sp =>
                new ScopedDraftPullPort((ask, ct) => InBoardScope(sp, (CardDraftPull publisher) => publisher.Publish(ask, ct))))
            // 'linear_move_state' (REQ-9, REQ-10)
            .AddScoped<LinearStateMover>().AddSingleton<ILinearStatePort>(static sp => new ScopedLinearStatePort((move, ct) => MoveScoped(sp, move, ct)))
            .AddScoped<AssignedSources>().AddScoped<BoardLinearProjectSync>()
            .AddScoped<ITriageBoardIntake, TriageBoardIntake>()
            // 'board-linear-sync' (issue 5524): pulls Linear issues onto project-backed boards every 2m
            .AddScoped<IScheduledService, BoardLinearSyncService>().AddSingleton(BoardLinearSyncService.BuiltIn);

    /// <summary>The worktree services that run after the Linear sync: the collision radar (#5511 PR 4) and then the PR sweep. They stay in this order because the services list shows them in registration order.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    private static IServiceCollection AddCollisionRadarAndSweep(this IServiceCollection services) =>
        services
            // #5511 PR 4: the radar's memory is one per process; a launch reads it through the port
            .AddSingleton<WorktreeChangeCache>()
            .AddScoped<WorktreeScanner>()
            .AddScoped<WorktreeCollisionRadar>()
            .AddSingleton<ITerraformClaims, TerraformClaims>()
            // 'worktree-collision-radar': collision.detected every 30s
            .AddScoped<IScheduledService, WorktreeCollisionRadarService>().AddSingleton(WorktreeCollisionRadarService.BuiltIn)
            // 'board-pr-sweep' (D14): a closed PR's bound worktrees turn reclaimable
            .AddScoped<IScheduledService, BoardPrSweepService>().AddSingleton(BoardPrSweepService.BuiltIn);

    /// <summary>Runs one call of a scoped board service for an engine block, which is a singleton.</summary>
    /// <param name="provider">The root provider.</param>
    /// <param name="action">The call.</param>
    /// <returns>The call's answer.</returns>
    internal static async ValueTask<Result<T>> InBoardScope<TService, T>(IServiceProvider provider, Func<TService, ValueTask<Result<T>>> action)
        where TService : notnull
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await action(scope.ServiceProvider.GetRequiredService<TService>()).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<BoardCardMade>> UpsertCardScoped(IServiceProvider provider, BoardCardToUpsert card,
        CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<WorkflowBoardWriter>().UpsertCard(card, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<string?> RepoOfScoped(IServiceProvider provider, string checkout, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<BoardRepos>().Of(checkout, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<BoardCardLinkedResult>> LinkCardScoped(IServiceProvider provider, BoardCardToLink link,
        CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<WorkflowBoardWriter>().LinkCard(link, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<BoardSettled>> SettleScoped(IServiceProvider provider, WorkflowRunId run, BoardCardId card,
        CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();   // why: the engine's blocks are singletons, the card writer and the PR records are scoped
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<BoardSettler>().Settle(run, card, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<BoardSettled?>> SettleByPrScoped(IServiceProvider provider, WorkflowRunId run, string pr,
        CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<BoardSettler>().SettleByPr(run, pr, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<LinearStateMoved>> MoveScoped(IServiceProvider provider, LinearStateMove move, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<LinearStateMover>().Move(move, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<bool>> SettleRunScoped(IServiceProvider provider, WorkflowRunId run, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<BoardRunOutcomes>().Settle(run, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<int>> SettleEndedScoped(IServiceProvider provider, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<BoardRunOutcomes>().SettleEnded(cancellationToken).ConfigureAwait(false);
        }
    }
}
