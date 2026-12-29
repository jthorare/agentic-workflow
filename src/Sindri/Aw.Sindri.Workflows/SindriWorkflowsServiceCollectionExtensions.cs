using System.Diagnostics;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Toolkits;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Results = Aw.Kernel.Results;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Registers the Temporal adapter (engine spec rev 8 §0): the dev server, the agent runtime's activities and the worker options.</summary>
public static class SindriWorkflowsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the dev server (the <see cref="ITemporalServer"/> port 'sindri serve' starts and stops), the activities, the
    /// worker's options, the <see cref="IInstanceRuntime"/> the workflow verbs use, and engine P4's stub
    /// <see cref="IItems"/> (until API P3), all under the one Sindri home
    /// <see cref="TemporalSettings"/> reads.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable (the Sindri home and the state root).</param>
    /// <param name="childStart">Makes the start info of a child process: the composition passes Infrastructure's child-environment factory (ARCH-PROC-001), so the dev server's shell gets the pod-mode environment.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddSindriWorkflows(this IServiceCollection services, Func<string, string?> environment, Func<string, IEnumerable<string>?, IReadOnlyDictionary<string, string?>?, ProcessStartInfo> childStart)
    {
        var settings = TemporalSettings.FromEnvironment(environment);
        return services
            .AddSingleton(settings)
            .AddSingleton(new WorkflowsHome(settings.Home))
            .AddSingleton(new TemporalDevServer(childStart))
            .AddSingleton<ITemporalServer, DevServerTemporal>()
            .AddAgentRuntime()
            .AddGraphEngine()
            .AddSingleton(provider => SindriWorker.Options(settings, provider.GetRequiredService<WorkerActivities>(), provider.GetRequiredService<HeldLease>()))
            .AddSingleton<TemporalFrontend>()
            .AddSingleton<ILaunchRequests, LaunchRequestsView>()       // API P10a U9: the item's launch still requested, read from the launches view (UI E-19)
            .AddSingleton<ITemporalWorker, SindriWorkerHost>()
            .AddSingleton<NoInstances>()                                // no workflow instance exists now: the reads that still ask find none
            .AddSingleton<IInstanceDirectory>(static sp => sp.GetRequiredService<NoInstances>())
            .AddSingleton<IInstanceRuntime>(static sp => sp.GetRequiredService<NoInstances>())
            .AddSingleton<IInstanceReader>(static sp => sp.GetRequiredService<NoInstances>())
            .AddSingleton<HomeFactStore>()
            .AddSingleton<IFactStore>(static sp => sp.GetRequiredService<HomeFactStore>())
            .AddSingleton<IFactContents>(static sp => sp.GetRequiredService<HomeFactStore>());   // the agent target resolver reads stored facts
    }

    /// <summary>The graph engine (issue 2258, PR 6): the run starter and its Temporal launcher, the queue advance, the blocks and the activities of <see cref="GraphWorkflow"/>.</summary>
    private static IServiceCollection AddGraphEngine(this IServiceCollection services)
    {
        return services
            .AddSingleton<GraphMirror>()
            .AddSingleton<IForEachLimitSource, ProfileForEachLimits>()
            .AddSingleton<IRunBudgetSource, ProfileRunBudget>()   // a run's token budget when its spec sets none: the profile's 'workflow.budget.tokens' (#3805)
            .AddSingleton<IGraphCallPort, GraphWorkflowCaller>()   // 'run_workflow' starts the other workflow's active revision (agent-first PR 9)
            .AddSingleton<IGraphResultPort, GraphRunResults>()   // 'workflow_result' reads a finished run (agent-first PR 9)
            .AddSingleton(static provider => FencedRegistry(provider))   // every write port is wrapped by its test version: it records instead of writing only while a test run's block runs (GraphFence)
            .AddSingleton(static provider => new TemporalGraphRunLauncher(provider.GetRequiredService<TemporalFrontend>(), provider.GetRequiredService<TemporalSettings>()))
            .AddSingleton<IGraphBlockCatalog>(static provider => provider.GetRequiredService<GraphBlockRegistry>())   // the validator reads what the engine runs, replacing the empty catalog
            .AddSingleton<IGraphRunLauncher>(static provider => provider.GetRequiredService<TemporalGraphRunLauncher>())
            .AddSingleton<IAgentNodeControl>(static provider => new TemporalAgentNodeControl(provider.GetRequiredService<TemporalFrontend>()))
            .AddSingleton<Core.Graph.Timers.IAgentTimerControl>(static provider => new TemporalAgentTimers(ct => provider.GetRequiredService<TemporalFrontend>().Connect(flag: null, ct), provider.GetRequiredService<TemporalSettings>()))
            .AddSingleton<IGraphRunCanceller>(static provider => new TemporalGraphRunCanceller(provider.GetRequiredService<TemporalFrontend>(), provider.GetRequiredService<IWorkflowRunStore>()))
            .AddSingleton<IGraphRunAnswerer>(static provider => new TemporalGraphRunAnswerer(provider.GetRequiredService<TemporalFrontend>()))   // the 'Answer' update of an ask_owner node (PR 9)
            .AddSingleton<GraphRunStarter>()
            .AddSingleton<IGraphRunStarter>(static provider => provider.GetRequiredService<GraphRunStarter>())
            .AddSingleton<IGraphQueueAdvance>(static provider => provider.GetRequiredService<GraphRunStarter>())
            .AddSingleton<IGraphRunProbe>(static provider => new TemporalGraphRunProbe(provider.GetRequiredService<TemporalFrontend>()))
            .AddSingleton<GraphRunRecovery>()
            .AddSingleton<IGraphRunRecovery>(static provider => provider.GetRequiredService<GraphRunRecovery>())
            .AddSingleton(static provider => new GraphRunItemRepair(provider.GetService<IRunItemRepair>(), provider.GetRequiredService<ILogger<GraphRunItemRepair>>()))
            .AddSingleton(static provider => new GraphRunBoardOutcome(provider.GetService<IBoardRunOutcomes>(), provider.GetRequiredService<ILogger<GraphRunBoardOutcome>>()))
            .AddSingleton(static provider => new GraphRunAnswerRerun(provider.GetService<IAnswerReruns>(), provider.GetRequiredService<ILogger<GraphRunAnswerRerun>>()))
            .AddSingleton<GraphRunAftermath>()
            .AddSingleton(static provider => new GraphRunBudget(provider.GetService<IRunBudgetSource>(), provider.GetService<IFrozenRunBudgets>()))
            .AddSingleton<GraphRunActivities>().AddSingleton<ViewsCatchUp>().AddSingleton<GraphBlockActivities>().AddSingleton<GraphActivities>();
    }

    // why: a test run walks these same blocks through ports that record their writes (spec 2026-11-12 §5.1), so the live registry is never a second copy; a read-only port (the clock, the code runner, the result reader, the loop limits) is passed as it is
    private static GraphBlockRegistry FencedRegistry(IServiceProvider provider) =>
        GraphBlockRegistry.Standard(GraphFence.Notify(provider.GetRequiredService<INotifyPort>()), GraphFence.Model(provider.GetRequiredService<IGraphModelPort>()), provider.GetRequiredService<IForEachLimitSource>(),
            [.. GraphBlockRegistry.FlowBlocks(GraphFence.Seen(provider.GetRequiredService<IGraphSeenStore>()), GraphFence.CreateItem(provider.GetRequiredService<ICreateItemPort>()), GraphFence.Calls(provider.GetRequiredService<IGraphCallPort>()), GraphFence.Http(provider.GetRequiredService<IGraphHttpPort>())),
             .. GraphBlockRegistry.ResultBlocks(provider.GetRequiredService<IGraphResultPort>()),
             .. GraphBlockRegistry.ParkingBlocks(GraphFence.Question(provider.GetRequiredService<IQuestionPort>()), provider.GetRequiredService<TimeProvider>()),
             .. GraphBlockRegistry.PrWaitBlocks(provider.GetRequiredService<IPullRequests>()),   // 'pr_wait' (#5511 PR 1): a read-only forge GET; the workflow parks on a timer between reads
             .. GraphBlockRegistry.PrReviewBlocks(GraphFence.Checkouts(provider.GetRequiredService<IPullCheckoutPort>()), provider.GetRequiredService<IPullRequests>(), provider.GetRequiredService<ITextScrubber>()),   // the review tool (issue 6774): fetches a head, reads the forge, posts nothing; a test run fetches nothing
             .. GraphBlockRegistry.MemoryBlocks(GraphFence.Memory(provider.GetRequiredService<IGraphMemoryPort>())),
             new CallToolBlock(GraphFence.Toolkits(provider.GetService<IRunningToolkits>() ?? NoToolkits.Instance), GraphFence.ConnectionTools(provider.GetRequiredService<IConnectionToolPort>())),   // 'call_tool' (PR 16b); with no toolkit runtime registered yet it reaches connections only
             .. GraphBlockRegistry.CodeBlocks(provider.GetRequiredService<ICodeRunPort>()),   // 'code' (PR 9c): C# in the sandboxed sindri-code-runner
             .. GraphBlockRegistry.TranscriptBlocks(provider.GetRequiredService<IGraphTranscriptPort>(), provider.GetRequiredService<TimeProvider>()),   // 'transcript_turns' and 'transcript_batch' (issue 3787): read-only, so no fence
             new BoardCardBlock(provider.GetRequiredService<IViewReader>(), provider.GetRequiredService<ILedgerReader>(), provider.GetRequiredService<IProjectorStatus>(), new ScopedOpenPrIndex((prs, token) => ClosedScoped(provider, prs, token)), provider.GetService<IGitHubIssueBodyReader>(), provider.GetRequiredService<IGraphModelPort>()),   // issue 6181: the card's issue text, fenced as it enters the run
             new BoardListCardsBlock(provider.GetRequiredService<IViewReader>(), provider.GetRequiredService<ILedgerReader>(), provider.GetRequiredService<IProjectorStatus>()),   // 'board_list_cards': read-only, so no fence
             .. GraphBlockRegistry.BoardWriteBlocks(GraphFence.BoardWrites(provider.GetRequiredService<IBoardWritePort>())),
             .. GraphBlockRegistry.BoardSettleBlocks(GraphFence.BoardSettle(provider.GetRequiredService<IBoardSettlePort>())),   // 'board_settle' (boards REQ-10): a test run records it
             .. GraphBlockRegistry.BoardWakeBlocks(GraphFence.BoardWake(provider.GetRequiredService<IBoardWakePort>())),   // 'board_card_wake' (issue 5979): a test run tells no agent
             .. GraphBlockRegistry.DraftPullBlocks(GraphFence.DraftPull(provider.GetRequiredService<IDraftPullPort>())),   // 'open_draft_pr' (issue 6266): a test run pushes nothing and opens no pull request
             .. GraphBlockRegistry.TriageBlocks(GraphFence.TriageAnswer(provider.GetRequiredService<ITriageAnswerPort>())),   // 'triage_answer' (Boards PR 7): a test run answers nothing
             .. GraphBlockRegistry.SkillBlocks(provider.GetRequiredService<ISkillCatalogPort>()),   // 'skill_catalog' (issue 3787, piece 4): the toolkit's skills; read-only, so no fence
             .. GraphBlockRegistry.LinearStateBlocks(GraphFence.LinearState(provider.GetRequiredService<ILinearStatePort>())),   // 'linear_move_state' (boards REQ-9, REQ-10): behind the card's gate
             .. GraphBlockRegistry.RunSkillBlocks(provider.GetService<ISkillBlocks>() ?? NoSkillBlocks.Instance),   // 'run_skill' (#4915): reads the loaded skill blocks; its session runs in the agent loop
             .. GraphBlockRegistry.MetaGateBlocks(GraphFence.MetaGate(provider.GetRequiredService<IMetaGatePort>())),
             .. GraphBlockRegistry.GateBlocks(GraphFence.CommandGate(new ReceiptedCommandGate(provider.GetRequiredService<ICommandGatePort>(), provider.GetService<Core.Graph.Timers.ICommandReceipts>())), provider.GetRequiredService<Core.Remote.IOwnerDevices>(), provider.GetRequiredService<TimeProvider>())]);   // 'invariant_gate', 'command_gate' (a test run starts no process) and 'schedule_once' (issue 5514)   // 'meta_gate_run' (D12): a test run records gate-run and merge-run

    // Engine P8 U3: LaunchAgentStep, WatchAgentStep, CloseAgentStep and what they use, and the worker's set of activity classes.
    private static IServiceCollection AddAgentRuntime(this IServiceCollection services)
    {
        services.TryAddSingleton<ReportRefusals>();
        services.TryAddSingleton<IReportOutputChecks, NoReportOutputChecks>();
        services.TryAddSingleton<IModelPickSettings, NoModelPickSettings>();   // the profile adapter replaces these two
        services.TryAddSingleton<IModelPickHistory, NoModelPickHistory>();
        return services
        .AddSingleton<AgentStepActivities>().AddSingleton<AgentLaunching>().AddSingleton<AgentLaunchWaiting>().AddSingleton<ModelPicker>().AddSingleton<ModelPickStore>().AddSingleton<ChallengerPick>().AddSingleton<AgentPlacing>().AddSingleton<AgentLaunchInputs>().AddSingleton<AgentClosing>()
        .AddSingleton<AgentRecovering>().AddSingleton<SkillStepWatching>().AddSingleton<AgentStepSelection>().AddSingleton<IStepOutputs, DiskStepOutputs>()
        .AddSingleton<UsageFlush>(static provider => (launch, ct) => FlushScoped(provider, launch, ct))
        .AddSingleton<AgentTargetResolver>().AddSingleton<AgentLaunchRecorder>().AddSingleton(AgentRuntimeOptions.Default)
        .AddSingleton<AgentLaunchEnded>()
        .AddSingleton(static p => new AgentLaunchStart(p.GetRequiredService<AgentLaunchWaiting>(), p.GetRequiredService<AgentLaunchRecorder>(), p.GetRequiredService<IRunDiff>(), p.GetRequiredService<AgentLaunchEnded>(), p.GetRequiredService<ModelPicker>(), standing: p.GetService<Core.Instructions.IStandingInstructions>()))
        .AddSingleton<AgentNodeReading>().AddSingleton<GraphResourceEnsurer>().AddSingleton<AgentNodeLaunching>().AddSingleton<IStepResumes>(static p => p.GetRequiredService<AgentNodeLaunching>()).AddSingleton<AgentSwitchSignals>().AddSingleton<AgentSessionWatch>().AddSingleton<AgentNodeRecovering>().AddSingleton<AgentNodeClosing>().AddSingleton<ServeDowntime>().AddSingleton<AgentNodeAsking>()   // PR 7: a 'run_agent' node's runtime
        .AddSingleton(static p => new SkillNodeRuntime(
            new SkillNodeLaunching(p.GetRequiredService<AgentNodeReading>(), p.GetRequiredService<AgentNodeLaunching>(), p.GetRequiredService<Core.Graph.IWorkflowStore>(), p.GetService<ISkillBlocks>() ?? NoSkillBlocks.Instance,
                p.GetRequiredService<IGraphModelPort>(), p.GetRequiredService<AgentLaunchStart>(), p.GetService<IResourceProvisioner>())
            {
                PrResolver = new SkillPrResolver(p.GetService<IPullRequests>(), p.GetService<IForgeRepos>()),
                ResultFolders = p.GetService<ISkillResultFolders>(),
            },
            ActivatorUtilities.CreateInstance<SkillNodeWatching>(p),
            new SkillPublicationWatching(p.GetRequiredService<IPrHead>(), p.GetRequiredService<AgentRuntimeOptions>(), p.GetRequiredService<TimeProvider>(), p.GetService<IForgeRepos>(), p.GetService<IPullRequests>())))   // #4915: a 'run_skill' node's launch and result watch
        .AddSingleton(static p => new AgentNodeFiles(p.GetRequiredService<ILaunchFiles>(), p.GetRequiredService<Core.Sandbox.Denials.IDenialFiles>()))
        .AddSingleton<IAgentNodeRuntime, AgentNodeRuntime>().AddSingleton<AgentNodeActivities>()
        .AddSingleton<AgentTimerActivities>().AddSingleton<CardSeatActivities>()
        .AddSingleton<WorkerActivities>();
    }

    // with no index registered the answer is "not known"
    private static async ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> ClosedScoped(IServiceProvider provider, IReadOnlyList<string> prs, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return scope.ServiceProvider.GetService<IOpenPrIndex>() is { } index
                ? await index.Closed(prs, cancellationToken).ConfigureAwait(false)
                : Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(value: null);
        }
    }

    private static async ValueTask FlushScoped(IServiceProvider provider, LaunchId launch, CancellationToken cancellationToken)
    {
        var scope = provider.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            _ = await scope.ServiceProvider.GetRequiredService<ISessionUsageSampler>().Flush(launch, cancellationToken).ConfigureAwait(false);
        }
    }
}
