using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.BindAgent;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.FocusRexSession;
using Aw.Sindri.Features.Instructions;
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
        _ = services.AddScoped<IValidator<SetStandingInstructionsRequest>, AcceptAllValidator<SetStandingInstructionsRequest>>().AddCommand<SetStandingInstructionsRequest, SetStandingInstructionsResponse, SetStandingInstructionsService>().AddScoped<IValidator<GetStandingInstructionsRequest>, AcceptAllValidator<GetStandingInstructionsRequest>>().AddQuery<GetStandingInstructionsRequest, GetStandingInstructionsResponse, GetStandingInstructionsService>();
        return services
            .AddScoped<IOpenPrHeads, ContextOpenPrIndex>().AddScoped<WorktreeEvents>().AddScoped<BoardWorktreeWatch>()   // issue 5328: the 'worktree.*' events the sweep reads its worktrees from
            .AddSingleton<CardRunIndex>().AddSingleton<SilentLaunches>().AddScoped<CardRunProgressReader>().AddScoped<BoardLiveSources>().AddScoped<CardEndedAgents>().AddScoped<BoardPullReads>().AddScoped<OpenPrBoardComposer>().AddScoped<IValidator<SetBoardAssigneeRequest>, AcceptAllValidator<SetBoardAssigneeRequest>>().AddCommand<SetBoardAssigneeRequest, SyncBoardLinearResponse, SetBoardAssigneeService>().AddScoped<IValidator<GetBoardsRequest>, AcceptAllValidator<GetBoardsRequest>>().AddQuery<GetBoardsRequest, GetBoardsResponse, GetBoardsService>().AddScoped<IOpenPrIndex, ContextOpenPrIndex>()
            .AddScoped<IValidator<FocusRexSessionRequest>, FocusRexSessionValidator>().AddCommand<FocusRexSessionRequest, FocusRexSessionResponse, FocusRexSessionService>()
            .AddScoped<RexBlockSessions>().AddScoped<BindAgentCardResolver>().AddScoped<BindAgentPeers>().AddScoped<IValidator<BindAgentRequest>, BindAgentValidator>().AddCommand<BindAgentRequest, BindAgentResponse, BindAgentService>()
            .AddSingleton<DefaultBoardsSeen>().AddScoped<BoardRepos>().AddScoped<BoardWriter>().AddScoped<DefaultBoards>().AddScoped<IValidator<CreateBoardRequest>, AcceptAllValidator<CreateBoardRequest>>().AddCommand<CreateBoardRequest, CreateBoardResponse, CreateBoardService>()
            .AddScoped<BoardWallCollector>().AddScoped<BoardWallAudit>().AddScoped<IValidator<SyncRexWallRequest>, AcceptAllValidator<SyncRexWallRequest>>().AddCommand<SyncRexWallRequest, SyncRexWallResponse, SyncRexWallService>().AddScoped<RexWallMoveLog>().AddScoped<IValidator<RestoreRexWallRequest>, AcceptAllValidator<RestoreRexWallRequest>>().AddCommand<RestoreRexWallRequest, RestoreRexWallResponse, RestoreRexWallService>()
            .AddScoped<BoardRevertWatch>().AddScoped<IBoardCards, BoardCards>().AddScoped<ICardMergeCards, BoardCards>()   // the one card writer (issue 5247), also the in-process port
            .AddScoped<PastedIssue>().AddScoped<PastedIssueCard>().AddScoped<IValidator<UpsertBoardCardRequest>, AcceptAllValidator<UpsertBoardCardRequest>>().AddUngatedCommand<UpsertBoardCardRequest, BoardCardResponse, UpsertBoardCardService>()   // #5952: a pasted issue asks GitHub and waits on the card lock; the writer reads the card fresh and keys each write, as for link and move
            .AddScoped<IValidator<LinkBoardCardRequest>, AcceptAllValidator<LinkBoardCardRequest>>().AddUngatedCommand<LinkBoardCardRequest, BoardCardResponse, LinkBoardCardService>()
            .AddScoped<IValidator<ReopenBoardCardRequest>, AcceptAllValidator<ReopenBoardCardRequest>>().AddUngatedCommand<ReopenBoardCardRequest, BoardCardResponse, ReopenBoardCardService>()
            .AddScoped<IValidator<ArchiveBoardCardRequest>, AcceptAllValidator<ArchiveBoardCardRequest>>().AddUngatedCommand<ArchiveBoardCardRequest, BoardCardResponse, ArchiveBoardCardService>()
            .AddSingleton<IColumnRuleState, ColumnRuleState>().AddSingleton<ICardAutomationGate, CardAutomationGate>()   // the per-card lock (REQ-9): one for the process, so every start, move and hands-off write meets on it
            .AddScoped<ICardRuns, CardRunsPort>().AddScoped<BoardCardRunStop>().AddScoped<BoardHandsOffSweep>()
            .AddScoped<IClosedIssueIndex, ContextClosedIssueIndex>().AddScoped<BoardRestingCards>().AddSingleton<ClosedPullMemory>().AddScoped<MergedCards>().AddScoped<BoardClosedIssueSweep>().AddScoped<BoardDoneRunsSweep>().AddScoped<BoardPrSweepWatches>()
            .AddScoped<IValidator<SetBoardCardHandsOffRequest>, AcceptAllValidator<SetBoardCardHandsOffRequest>>().AddUngatedCommand<SetBoardCardHandsOffRequest, BoardCardHandsOffResponse, SetBoardCardHandsOffService>()   // waits on per-card ICardAutomationGate.Owner (which LinearStateMover holds across Linear HTTPS writes); ungated so it never starves CommandGateLock
            .AddScoped<IBoardCardDetails, BoardCards>().AddScoped<IValidator<SetBoardCardDetailsRequest>, AcceptAllValidator<SetBoardCardDetailsRequest>>().AddUngatedCommand<SetBoardCardDetailsRequest, BoardCardResponse, SetBoardCardDetailsService>()
            .AddScoped<BoardBindings>().AddScoped<IBoardBindingSync>(static sp => sp.GetRequiredService<BoardBindings>()).AddScoped<BoardBindingDispatcher>().AddScoped<ColumnOutcomeRouter>().AddSingleton<BoardRunPass>().AddScoped<BoardRunOutcomes>().AddScoped<IBoardBindingDispatcher>(static sp => sp.GetRequiredService<BoardBindingDispatcher>()).AddSingleton<IBoardRunOutcomes>(static sp => new ScopedBoardRunOutcomes((run, ct) => SettleRunScoped(sp, run, ct), ct => SettleEndedScoped(sp, ct)))   // column-to-workflow bindings (#5248) and Auto-move (#5567)
            .AddScoped<IValidator<ListBoardBindingsRequest>, AcceptAllValidator<ListBoardBindingsRequest>>().AddQuery<ListBoardBindingsRequest, ListBoardBindingsResponse, ListBoardBindingsService>()
            .AddScoped<ColumnSkillCheck>().AddScoped<IValidator<ListColumnSkillsRequest>, AcceptAllValidator<ListColumnSkillsRequest>>().AddQuery<ListColumnSkillsRequest, ListColumnSkillsResponse, ListColumnSkillsService>().AddScoped<IValidator<SaveBoardBindingRequest>, AcceptAllValidator<SaveBoardBindingRequest>>().AddCommand<SaveBoardBindingRequest, BoardBindingResponse, SaveBoardBindingService>()
            .AddScoped<IValidator<SetBoardBindingStateRequest>, AcceptAllValidator<SetBoardBindingStateRequest>>().AddCommand<SetBoardBindingStateRequest, BoardBindingResponse, SetBoardBindingStateService>()
            .AddScoped<IValidator<SetBoardSettingsRequest>, AcceptAllValidator<SetBoardSettingsRequest>>().AddCommand<SetBoardSettingsRequest, BoardSettingsResponse, SetBoardSettingsService>().AddScoped<IValidator<ArchiveBoardRequest>, AcceptAllValidator<ArchiveBoardRequest>>().AddCommand<ArchiveBoardRequest, ArchiveBoardResponse, ArchiveBoardService>()
            .AddScoped<IValidator<AnswerForOwnerRequest>, AcceptAllValidator<AnswerForOwnerRequest>>().AddCommand<AnswerForOwnerRequest, AnswerForOwnerResponse, AnswerForOwnerService>().AddScoped<IValidator<ListBoardDefinitionsRequest>, AcceptAllValidator<ListBoardDefinitionsRequest>>().AddQuery<ListBoardDefinitionsRequest, ListBoardDefinitionsResponse, ListBoardDefinitionsService>().AddScoped<IValidator<ApplyBoardDefinitionRequest>, AcceptAllValidator<ApplyBoardDefinitionRequest>>().AddCommand<ApplyBoardDefinitionRequest, ApplyBoardDefinitionResponse, ApplyBoardDefinitionService>()
            .AddScoped<IValidator<SetBoardMergePermissionRequest>, AcceptAllValidator<SetBoardMergePermissionRequest>>().AddCommand<SetBoardMergePermissionRequest, SetBoardMergePermissionResponse, SetBoardMergePermissionService>().AddScoped<IValidator<SetCardMergePermissionRequest>, AcceptAllValidator<SetCardMergePermissionRequest>>().AddCommand<SetCardMergePermissionRequest, SetCardMergePermissionResponse, SetCardMergePermissionService>().AddScoped<IValidator<MergeCardRequest>, AcceptAllValidator<MergeCardRequest>>().AddCommand<MergeCardRequest, MergeCardResponse, MergeCardService>()
            .AddScoped<IValidator<MoveBoardCardRequest>, AcceptAllValidator<MoveBoardCardRequest>>().AddUngatedCommand<MoveBoardCardRequest, BoardCardResponse, MoveBoardCardService>().AddScoped<IValidator<FinishColumnSkillRequest>, AcceptAllValidator<FinishColumnSkillRequest>>().AddUngatedCommand<FinishColumnSkillRequest, FinishColumnSkillResponse, FinishColumnSkillService>()   // ungated: waits on per-card lock and terminal/agent dispatch
            .AddScoped<CardStatuses>().AddScoped<IAskingCards, BoardAskingCards>().AddScoped<CardSubtasks>().AddScoped<ICardLaunchNames, CardLaunchNames>().AddScoped<BoardReading>().AddScoped<BoardReplyHistory>().AddScoped<CardReplyTargets>().AddScoped<CardReplyReader>().AddScoped<CardReplySender>().AddSingleton<CardWakeTurns>().AddScoped<ISessionMessages, CardWakeMessages>().AddScoped<CardReplyQueue>().AddScoped<CardTerminal>().AddScoped<CardWakePorts>().AddScoped<CardWakeDelivery>().AddScoped<ICardWakeDelivery>(sp => sp.GetRequiredService<CardWakeDelivery>()).AddSingleton<TerminalInputTimes>().AddScoped<CardOldSession>().AddScoped<CardAgentResume>().AddScoped<CardAgentProof>().AddScoped<CardOpenedMessages>().AddScoped<CardFirstLook>().AddScoped<CardFirstPlace>().AddScoped<CardAgentUsage>().AddScoped<CardFirstReadiness>().AddScoped<CardFirstRequest>().AddScoped<CardFirstAgent>().AddScoped<CardResumeGate>().AddScoped<CardAgentStarts>().AddScoped<ICardLiveAgent, CardLiveAgent>().AddScoped<CardSeatNotes>().AddScoped<CardSeats>().AddScoped<ICardSeats>(static sp => new CardSeatChoices(sp.GetRequiredService<CardSeats>(), sp.GetRequiredService<IAgentCatalog>(), sp.GetRequiredService<IStartChecks>())).AddScoped<IColumnSkills, ColumnSkills>().AddScoped<CardColumnLines>().AddScoped<CardWakeArrival>().AddScoped<CardColumnRule>().AddScoped<CardCallerAgent>().AddScoped<CardColumnStarts>().AddScoped<ColumnSkillLine>().AddScoped<ICardColumnBrief, ColumnBriefs>().AddScoped<CardBriefRecords>().AddScoped<CardBriefing>().AddScoped<CardExtras>().AddSingleton<ICardColumnEntry, CardHistoryEntries>().AddSingleton<ICardSkillOutputs, NoSkillOutputs>().AddScoped<CardReplyRecords>()
            .AddScoped<IValidator<ReplyToCardRequest>, AcceptAllValidator<ReplyToCardRequest>>().AddUngatedCommand<ReplyToCardRequest, ReplyToCardResponse, ReplyToCardService>()   // ungated: a terminal or workflow send must not hold the command gate
            .AddScoped<IValidator<ReleaseCardReplyRequest>, AcceptAllValidator<ReleaseCardReplyRequest>>().AddUngatedCommand<ReleaseCardReplyRequest, ReplyToCardResponse, ReleaseCardReplyService>()
            .AddScoped<WorkflowBoardCreator>().AddScoped<WorkflowBoardCardUpserter>().AddScoped<WorkflowBoardCardLinker>().AddScoped<WorkflowBoardCardMover>().AddScoped<WorkflowBoardWriter>()
            .AddSingleton<IBoardWritePort>(static sp => new ScopedBoardWritePort((b, ct) => InBoardScope(sp, (WorkflowBoardWriter writer) => writer.CreateBoard(b, ct)), (c, ct) => UpsertCardScoped(sp, c, ct), (l, ct) => LinkCardScoped(sp, l, ct), (m, ct) => InBoardScope(sp, (WorkflowBoardWriter writer) => writer.MoveCard(m, ct))))
            .AddSingleton<ICardAgentLinks>(static sp => new CardAgentLinks(sp.GetRequiredService<IBoardWritePort>(), (checkout, ct) => RepoOfScoped(sp, checkout, ct), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<CardAgentLinks>>()))
            .AddBoardReads()
            .AddTrackerPorts()
            .AddMateSlices()
            .AddCollisionRadarAndSweep().AddCardBatches();
    }

    /// <summary>A board's PR radar, one card in full, and the board's numbers.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    private static IServiceCollection AddCardBatches(this IServiceCollection services) =>
        services.AddScoped<IBoardCardBatches, BoardCards>().AddScoped<IValidator<AddBoardCardsRequest>, AcceptAllValidator<AddBoardCardsRequest>>().AddUngatedCommand<AddBoardCardsRequest, AddBoardCardsResponse, AddBoardCardsService>()   // up to 50 writes of the one card writer, keyed as for an add;

    private static IServiceCollection AddBoardReads(this IServiceCollection services) =>
        services
            .AddScoped<IValidator<GetBoardPrRadarRequest>, AcceptAllValidator<GetBoardPrRadarRequest>>().AddQuery<GetBoardPrRadarRequest, GetBoardPrRadarResponse, GetBoardPrRadarService>()
            .AddScoped<IValidator<GetBoardCardRequest>, AcceptAllValidator<GetBoardCardRequest>>().AddQuery<GetBoardCardRequest, GetBoardCardResponse, GetBoardCardService>()
            .AddScoped<CardMergeLook>()
            .AddScoped<IValidator<GetCardMergeRequest>, AcceptAllValidator<GetCardMergeRequest>>().AddQuery<GetCardMergeRequest, GetCardMergeResponse, GetCardMergeService>()
            .AddScoped<IValidator<GetBoardNumbersRequest>, AcceptAllValidator<GetBoardNumbersRequest>>().AddQuery<GetBoardNumbersRequest, GetBoardNumbersResponse, GetBoardNumbersService>()
            .AddScoped<IValidator<ListBoardAgentsRequest>, AcceptAllValidator<ListBoardAgentsRequest>>().AddQuery<ListBoardAgentsRequest, ListBoardAgentsResponse, ListBoardAgentsService>()
            .AddScoped<AgentLimitStops>().AddScoped<IValidator<ListAgentChoicesRequest>, AcceptAllValidator<ListAgentChoicesRequest>>().AddQuery<ListAgentChoicesRequest, ListAgentChoicesResponse, ListAgentChoicesService>();

    /// <summary>The Mate's reads and its restart.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    private static IServiceCollection AddMateSlices(this IServiceCollection services) =>
        services
            .AddScoped<IValidator<Mate.GetMateRequest>, AcceptAllValidator<Mate.GetMateRequest>>().AddQuery<Mate.GetMateRequest, Mate.MateStatus, Mate.GetMateService>()
            .AddScoped<Mate.MateEventClassifier>()   // issue 5730: what the Mate watch wakes on
            .AddSingleton<Mate.MateWatchGate>().AddScoped<Mate.MateLiveWait>().AddScoped<IValidator<Mate.WatchMateRequest>, Mate.WatchMateValidator>().AddQuery<Mate.WatchMateRequest, Mate.MateBatch, Mate.WatchMateService>()
            .AddScoped<Mate.MateSeat>().AddScoped<Mate.MateRunner>().AddScoped<Mate.MateKeeper>().AddSingleton<Mate.MateStarts>()   // issue 5966: one reading of the session, its start, its recovery
            .AddScoped<Mate.RestartMateRun>()
            .AddScoped<Mate.MateSight>().AddScoped<Mate.MateUsage>().AddScoped<Mate.MateAgents>().AddScoped<Mate.MateHandoff>().AddScoped<Mate.MateSwitcher>()   // issue 5696: another agent goes on as the Mate
            .AddScoped<IValidator<Mate.SwitchMateRequest>, AcceptAllValidator<Mate.SwitchMateRequest>>().AddUngatedCommand<Mate.SwitchMateRequest, Mate.MateStatus, Mate.SwitchMateService>()   // takes seconds; it waits for its turn itself, like the restart
            .AddSingleton<Mate.MateSeats>().AddScoped<IValidator<Mate.GetMateMessagesRequest>, AcceptAllValidator<Mate.GetMateMessagesRequest>>().AddQuery<Mate.GetMateMessagesRequest, Mate.GetMateMessagesResponse, Mate.GetMateMessagesService>()   // issue 5668: the owner's chat with the Mate
            .AddScoped<IValidator<Mate.MessageMateRequest>, AcceptAllValidator<Mate.MessageMateRequest>>().AddUngatedCommand<Mate.MessageMateRequest, Mate.MessageMateResponse, Mate.MessageMateService>()   // a send waits a second for the input box; the service checks its own input and sends one at a time
            .AddSingleton<Mate.MateAskGate>().AddScoped<Mate.MateAskRights>().AddScoped<IValidator<Mate.GetMateAskRequest>, AcceptAllValidator<Mate.GetMateAskRequest>>().AddQuery<Mate.GetMateAskRequest, Mate.MateAskView, Mate.GetMateAskService>()   // card agents asking the home Mate (issue 6109)
            .AddScoped<IValidator<Mate.AskMateRequest>, AcceptAllValidator<Mate.AskMateRequest>>().AddUngatedCommand<Mate.AskMateRequest, Mate.MateAskView, Mate.AskMateService>().AddScoped<IValidator<Mate.AnswerMateAskRequest>, AcceptAllValidator<Mate.AnswerMateAskRequest>>().AddCommand<Mate.AnswerMateAskRequest, Mate.MateAskView, Mate.AnswerMateAskService>()
            .AddScoped<IValidator<Mate.RestartMateRequest>, AcceptAllValidator<Mate.RestartMateRequest>>().AddUngatedCommand<Mate.RestartMateRequest, Mate.MateStatus, Mate.RestartMateService>();   // a restart takes seconds and a paired phone can ask for one; the service runs them one at a time itself

    /// <summary>The settle and Linear state ports, then the Linear sync and its service, which registers before the collision radar.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    private static IServiceCollection AddTrackerPorts(this IServiceCollection services) =>
        services
            .AddScoped<BoardSettleAuthority>().AddScoped<BoardSettleLookup>().AddScoped<WorktreeAgents>().AddScoped<CardRunWorktrees>().AddScoped<BoardSettleWorktrees>().AddScoped<EndedRunList>().AddScoped<EndedRunChecks>().AddScoped<EndedRunTrees>().AddSingleton<EndedRunKept>().AddScoped<BoardSettler>()
            .AddSingleton<IBoardSettlePort>(static sp => new ScopedBoardSettlePort((run, card, ct) => SettleScoped(sp, run, card, ct), (run, pr, ct) => SettleByPrScoped(sp, run, pr, ct)))   // 'board_settle' (REQ-10)
            .AddScoped<CardOwnAgents>().AddSingleton<CardSwitchWarnings>().AddScoped<CardSwitchSeat>().AddScoped<CardSwitchStop>().AddScoped<CardHandoff>().AddScoped<CardSwitchAuto>().AddScoped<CardAgentSwitch>().AddSingleton<CardStepSeats>().AddScoped<CardSeatHolder>().AddScoped<CardAgentRest>().AddScoped<CardOwnAgentStop>().AddScoped<CardStepSeat>().AddSingleton<ICardStepSeat>(static sp => new ScopedCardStepSeat((run, step, held, ct) => InBoardScope(sp, (CardStepSeat seat) => held ? seat.ClaimHeld(run, step, ct) : seat.Claim(run, step, ct)), sp.GetRequiredService<CardStepSeats>()))   // a card never has two agents (issue 6086)
            .AddSingleton<BoardBaseChecks>().AddScoped<BoardMainRed>().AddScoped<BoardWakeRuns>().AddScoped<BoardWakeMessenger>().AddScoped<BoardCardWaker>().AddSingleton<IBoardWakePort>(static sp => new ScopedBoardWakePort((ask, ct) => InBoardScope(sp, (BoardCardWaker waker) => waker.Wake(ask, ct))))   // 'board_card_wake' (issue 5979)
            .AddScoped<ICardPullNames, CardPullNames>().AddScoped<PullCheckoutPort>().AddSingleton<IPullCheckoutPort>(static sp => new ScopedPullCheckoutPort(call => InBoardScope(sp, (PullCheckoutPort port) => call(port)))).AddScoped<DraftPullPublisher>().AddScoped<CardPullShown>().AddScoped<CardBranches>().AddScoped<BranchPulls>().AddScoped<CardBranchPulls>().AddScoped(static sp => ActivatorUtilities.CreateInstance<CardDraftPull>(sp, sp.GetRequiredService<DraftPullPublisher>())).AddSingleton<IDraftPullPort>(static sp => new ScopedDraftPullPort((ask, ct) => InBoardScope(sp, (CardDraftPull publisher) => publisher.Publish(ask, ct))))   // 'open_draft_pr' (issue 6266)
            .AddScoped<LinearStateMover>().AddSingleton<ILinearStatePort>(static sp => new ScopedLinearStatePort((move, ct) => MoveScoped(sp, move, ct)))   // 'linear_move_state' (REQ-9, REQ-10)
            .AddScoped<AssignedSources>().AddScoped<BoardLinearProjectSync>()
            .AddScoped<ITriageBoardIntake, TriageBoardIntake>()
            .AddScoped<IValidator<SyncBoardLinearRequest>, AcceptAllValidator<SyncBoardLinearRequest>>().AddUngatedCommand<SyncBoardLinearRequest, SyncBoardLinearResponse, SyncBoardLinearService>()
            .AddScoped<IScheduledService, BoardLinearSyncService>().AddSingleton(BoardLinearSyncService.BuiltIn);   // 'board-linear-sync' (issue 5524): pulls Linear issues onto project-backed boards every 2m

    /// <summary>The worktree services that run after the Linear sync: the collision radar (#5511 PR 4) and then the PR sweep. They stay in this order because the services list shows them in registration order.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    private static IServiceCollection AddCollisionRadarAndSweep(this IServiceCollection services) =>
        services
            .AddSingleton<WorktreeChangeCache>().AddScoped<WorktreeScanner>().AddScoped<WorktreeCollisionRadar>().AddSingleton<ITerraformClaims, TerraformClaims>()   // #5511 PR 4: the radar's memory is one per process; a launch reads it through the port
            .AddScoped<IScheduledService, WorktreeCollisionRadarService>().AddSingleton(WorktreeCollisionRadarService.BuiltIn)   // 'worktree-collision-radar': collision.detected every 30s
            .AddScoped<IScheduledService, BoardPrSweepService>().AddSingleton(BoardPrSweepService.BuiltIn);   // 'board-pr-sweep' (D14): a closed PR's bound worktrees turn reclaimable

    private static async ValueTask<Result<T>> InBoardScope<TService, T>(IServiceProvider provider, Func<TService, ValueTask<Result<T>>> action)
        where TService : notnull
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await action(scope.ServiceProvider.GetRequiredService<TService>()).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<BoardCardMade>> UpsertCardScoped(IServiceProvider provider, BoardCardToUpsert card, CancellationToken cancellationToken)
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

    private static async ValueTask<Result<BoardCardLinkedResult>> LinkCardScoped(IServiceProvider provider, BoardCardToLink link, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<WorkflowBoardWriter>().LinkCard(link, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<BoardSettled>> SettleScoped(IServiceProvider provider, WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();   // why: the engine's blocks are singletons, the card writer and the PR records are scoped
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<BoardSettler>().Settle(run, card, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<BoardSettled?>> SettleByPrScoped(IServiceProvider provider, WorkflowRunId run, string pr, CancellationToken cancellationToken)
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
