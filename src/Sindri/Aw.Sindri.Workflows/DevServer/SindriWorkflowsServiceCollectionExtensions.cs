using System.Diagnostics;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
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
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Results = Aw.Kernel.Results;

namespace Aw.Sindri.Infrastructure.Workflows.DevServer;

/// <summary>Registers the Temporal adapter (engine spec rev 8 §0): the dev server, the agent runtime's activities and the worker options.</summary>
public static class SindriWorkflowsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the dev server (the <see cref="ITemporalServer"/> port 'sindri serve' starts and stops), the activities, the
    /// worker's options and the <see cref="IInstanceReader"/> that finds no instance, all under the one Sindri home
    /// <see cref="TemporalSettings"/> reads.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable (the Sindri home and the state root).</param>
    /// <param name="childStart">Makes the start info of a child process: the composition passes Infrastructure's child-environment factory (ARCH-PROC-001), so the dev server's shell gets the pod-mode environment.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddSindriWorkflows(this IServiceCollection services, Func<string, string?> environment,
        Func<string, IEnumerable<string>?, IReadOnlyDictionary<string, string?>?, ProcessStartInfo> childStart)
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
            .AddSingleton<ITemporalWorker, SindriWorkerHost>()
            .AddSingleton<IInstanceReader, NoInstances>()   // no workflow instance exists now: the reads that still ask find none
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
            // a run's token budget when its spec sets none: the profile's 'workflow.budget.tokens' (#3805)
            .AddSingleton<IRunBudgetSource, ProfileRunBudget>()
            .AddSingleton<IGraphCallPort, GraphWorkflowCaller>()   // 'run_workflow' starts the other workflow's active revision (agent-first PR 9)
            .AddSingleton<IGraphResultPort, GraphRunResults>()   // 'workflow_result' reads a finished run (agent-first PR 9)
                                                                 // every write port is wrapped by its test version: it records instead of writing only while a test run's block runs (GraphFence)
            .AddSingleton(static provider => FencedRegistry(provider))
            .AddSingleton(static provider =>
                new TemporalGraphRunLauncher(provider.GetRequiredService<TemporalFrontend>(), provider.GetRequiredService<TemporalSettings>()))
            // the validator reads what the engine runs, replacing the empty catalog
            .AddSingleton<IGraphBlockCatalog>(static provider => provider.GetRequiredService<GraphBlockRegistry>())
            .AddSingleton<IGraphRunLauncher>(static provider => provider.GetRequiredService<TemporalGraphRunLauncher>())
            .AddSingleton<IAgentNodeControl>(static provider => new TemporalAgentNodeControl(provider.GetRequiredService<TemporalFrontend>()))
            .AddSingleton<Core.Graph.Timers.IAgentTimerControl>(static provider =>
                new TemporalAgentTimers(ct =>
                    provider.GetRequiredService<TemporalFrontend>().Connect(flag: null, ct), provider.GetRequiredService<TemporalSettings>()))
            .AddSingleton<IGraphRunCanceller>(static provider =>
                new TemporalGraphRunCanceller(provider.GetRequiredService<TemporalFrontend>(), provider.GetRequiredService<IWorkflowRunStore>()))
            // the 'Answer' update of an ask_owner node (PR 9)
            .AddSingleton<IGraphRunAnswerer>(static provider => new TemporalGraphRunAnswerer(provider.GetRequiredService<TemporalFrontend>()))
            .AddSingleton<GraphRunStarter>()
            .AddSingleton<IGraphRunStarter>(static provider => provider.GetRequiredService<GraphRunStarter>())
            .AddSingleton<IGraphQueueAdvance>(static provider => provider.GetRequiredService<GraphRunStarter>())
            .AddSingleton<IGraphRunProbe>(static provider => new TemporalGraphRunProbe(provider.GetRequiredService<TemporalFrontend>()))
            .AddSingleton<GraphRunRecovery>()
            .AddSingleton<IGraphRunRecovery>(static provider => provider.GetRequiredService<GraphRunRecovery>())
            .AddSingleton(static provider =>
                new GraphRunItemRepair(provider.GetService<IRunItemRepair>(), provider.GetRequiredService<ILogger<GraphRunItemRepair>>()))
            .AddSingleton(static provider =>
                new GraphRunBoardOutcome(provider.GetService<IBoardRunOutcomes>(), provider.GetRequiredService<ILogger<GraphRunBoardOutcome>>()))
            .AddSingleton(static provider =>
                new GraphRunAnswerRerun(provider.GetService<IAnswerReruns>(), provider.GetRequiredService<ILogger<GraphRunAnswerRerun>>()))
            .AddSingleton<GraphRunAftermath>()
            .AddSingleton(static provider => new GraphRunBudget(provider.GetService<IRunBudgetSource>(), provider.GetService<IFrozenRunBudgets>()))
            .AddSingleton<GraphRunActivities>().AddSingleton<ViewsCatchUp>().AddSingleton<GraphBlockActivities>().AddSingleton<GraphActivities>();
    }

    // why: a test run walks these same blocks through ports that record their writes (spec 2026-11-12 §5.1), so the live registry is never a second copy; a read-only port (the clock, the code runner, the result reader, the loop limits) is passed as it is
    private static GraphBlockRegistry FencedRegistry(IServiceProvider provider) =>
        GraphBlockRegistry.Standard(GraphFence.Notify(provider.GetRequiredService<INotifyPort>()),
            GraphFence.Model(provider.GetRequiredService<IGraphModelPort>()), provider.GetRequiredService<IForEachLimitSource>(),
            [.. GraphBlockRegistry.FlowBlocks(GraphFence.Seen(provider.GetRequiredService<IGraphSeenStore>()),
                GraphFence.CreateItem(provider.GetRequiredService<ICreateItemPort>()), GraphFence.Calls(provider.GetRequiredService<IGraphCallPort>()),
                    GraphFence.Http(provider.GetRequiredService<IGraphHttpPort>())),
             .. GraphBlockRegistry.ResultBlocks(provider.GetRequiredService<IGraphResultPort>()),
             .. GraphBlockRegistry.ParkingBlocks(GraphFence.Question(provider.GetRequiredService<IQuestionPort>()),
                 provider.GetRequiredService<TimeProvider>()),
             // 'pr_wait' (#5511 PR 1): a read-only forge GET; the workflow parks on a timer between reads
             .. GraphBlockRegistry.PrWaitBlocks(provider.GetRequiredService<IPullRequests>()),
             // the review tool (issue 6774): fetches a head, reads the forge, posts nothing; a test run fetches nothing
             .. GraphBlockRegistry.PrReviewBlocks(GraphFence.Checkouts(provider.GetRequiredService<IPullCheckoutPort>()),
                 provider.GetRequiredService<IPullRequests>(), provider.GetRequiredService<ITextScrubber>()),
             .. GraphBlockRegistry.MemoryBlocks(GraphFence.Memory(provider.GetRequiredService<IGraphMemoryPort>())),
             // 'call_tool' (PR 16b); with no toolkit runtime registered yet it reaches connections only
             new CallToolBlock(GraphFence.Toolkits(provider.GetService<IRunningToolkits>() ?? NoToolkits.Instance),
                 GraphFence.ConnectionTools(provider.GetRequiredService<IConnectionToolPort>())),
             .. GraphBlockRegistry.CodeBlocks(provider.GetRequiredService<ICodeRunPort>()),   // 'code' (PR 9c): C# in the sandboxed sindri-code-runner
             // 'transcript_turns' and 'transcript_batch' (issue 3787): read-only, so no fence
             .. GraphBlockRegistry.TranscriptBlocks(provider.GetRequiredService<IGraphTranscriptPort>(), provider.GetRequiredService<TimeProvider>()),
             // issue 6181: the card's issue text, fenced as it enters the run
             new BoardCardBlock(provider.GetRequiredService<IViewReader>(), provider.GetRequiredService<ILedgerReader>(),
                 provider.GetRequiredService<IProjectorStatus>(), new ScopedOpenPrIndex((prs, token) =>
                     ClosedScoped(provider, prs, token)), provider.GetService<IGitHubIssueBodyReader>(), provider.GetRequiredService<IGraphModelPort>()),
             // 'board_list_cards': read-only, so no fence
             new BoardListCardsBlock(provider.GetRequiredService<IViewReader>(), provider.GetRequiredService<ILedgerReader>(),
                 provider.GetRequiredService<IProjectorStatus>()),
             .. GraphBlockRegistry.BoardWriteBlocks(GraphFence.BoardWrites(provider.GetRequiredService<IBoardWritePort>())),
             // 'board_settle' (boards REQ-10): a test run records it
             .. GraphBlockRegistry.BoardSettleBlocks(GraphFence.BoardSettle(provider.GetRequiredService<IBoardSettlePort>())),
             // 'proof_evaluate' and 'board_card_merge': a test run runs no proof command and merges nothing
             .. GraphBlockRegistry.ProofBlocks(GraphFence.ProofGate(provider.GetRequiredService<IProofGatePort>()),
                 GraphFence.BoardMerge(provider.GetRequiredService<IBoardMergePort>())),
             // 'board_card_wake' (issue 5979): a test run tells no agent
             .. GraphBlockRegistry.BoardWakeBlocks(GraphFence.BoardWake(provider.GetRequiredService<IBoardWakePort>())),
             // 'open_draft_pr' (issue 6266): a test run pushes nothing and opens no pull request
             .. GraphBlockRegistry.DraftPullBlocks(GraphFence.DraftPull(provider.GetRequiredService<IDraftPullPort>())),
             // 'triage_answer' (Boards PR 7): a test run answers nothing
             .. GraphBlockRegistry.TriageBlocks(GraphFence.TriageAnswer(provider.GetRequiredService<ITriageAnswerPort>())),
             // 'skill_catalog' (issue 3787, piece 4): the toolkit's skills; read-only, so no fence
             .. GraphBlockRegistry.SkillBlocks(provider.GetRequiredService<ISkillCatalogPort>()),
             // 'linear_move_state' (boards REQ-9, REQ-10): behind the card's gate
             .. GraphBlockRegistry.LinearStateBlocks(GraphFence.LinearState(provider.GetRequiredService<ILinearStatePort>())),
             // 'run_skill' (#4915): reads the loaded skill blocks; its session runs in the agent loop
             .. GraphBlockRegistry.RunSkillBlocks(provider.GetService<ISkillBlocks>() ?? NoSkillBlocks.Instance),
             .. GraphBlockRegistry.MetaGateBlocks(GraphFence.MetaGate(provider.GetRequiredService<IMetaGatePort>())),
             // 'invariant_gate', 'command_gate' (a test run starts no process) and 'schedule_once' (issue 5514)   // 'meta_gate_run' (D12): a test run records gate-run and merge-run
             .. GraphBlockRegistry.GateBlocks(GraphFence.CommandGate(new ReceiptedCommandGate(provider.GetRequiredService<ICommandGatePort>(),
                 provider.GetService<Core.Graph.Timers.ICommandReceipts>())),
                 provider.GetRequiredService<Core.Remote.IOwnerDevices>(), provider.GetRequiredService<TimeProvider>())]);

    // Engine P8 U3: LaunchAgentStep, WatchAgentStep, CloseAgentStep and what they use, and the worker's set of activity classes.
    private static IServiceCollection AddAgentRuntime(this IServiceCollection services)
    {
        services.TryAddSingleton<ReportRefusals>();
        services.TryAddSingleton<IReportOutputChecks, NoReportOutputChecks>();
        services.TryAddSingleton<IModelPickSettings, NoModelPickSettings>();   // the profile adapter replaces these two
        services.TryAddSingleton<IModelPickHistory, NoModelPickHistory>();
        return services
        .AddSingleton<AgentStepActivities>()
        .AddSingleton<AgentLaunching>()
        .AddSingleton<AgentLaunchWaiting>()
        .AddSingleton<NodeQuota>()
        .AddSingleton<ModelPicker>()
        .AddSingleton<ModelPickStore>()
        .AddSingleton<ChallengerPick>()
        .AddSingleton<AgentPlacing>()
        .AddSingleton<AgentLaunchInputs>()
        .AddSingleton<AgentClosing>()
        .AddSingleton<AgentRecovering>().AddSingleton<SkillStepWatching>().AddSingleton<AgentStepSelection>().AddSingleton<IStepOutputs, DiskStepOutputs>()
        .AddSingleton<UsageFlush>(static provider => (launch, ct) => FlushScoped(provider, launch, ct))
        .AddSingleton<AgentTargetResolver>().AddSingleton<AgentLaunchRecorder>().AddSingleton(AgentRuntimeOptions.Default)
        .AddSingleton<AgentLaunchEnded>()
        .AddSingleton(static p =>
            new AgentLaunchStart(p.GetRequiredService<AgentLaunchWaiting>(), p.GetRequiredService<AgentLaunchRecorder>(), p.GetRequiredService<IRunDiff>(),
                p.GetRequiredService<AgentLaunchEnded>(), p.GetRequiredService<ModelPicker>(),
                    standing: p.GetService<Core.Instructions.IStandingInstructions>()))
        // PR 7: a 'run_agent' node's runtime
        .AddSingleton<AgentNodeReading>()
        .AddSingleton<GraphResourceEnsurer>()
        .AddSingleton<AgentNodeLaunching>()
        .AddSingleton<IStepResumes>(static p => p.GetRequiredService<AgentNodeLaunching>())
        .AddSingleton<AgentSwitchSignals>()
        .AddSingleton<AgentSessionWatch>()
        .AddSingleton<AgentNodeRecovering>()
        .AddSingleton<AgentNodeClosing>()
        .AddSingleton<ServeDowntime>()
        .AddSingleton<AgentNodeAsking>()
        .AddSingleton(static p => new SkillNodeRuntime(
            new SkillNodeLaunching(p.GetRequiredService<AgentNodeReading>(), p.GetRequiredService<AgentNodeLaunching>(),
                p.GetRequiredService<Core.Graph.IWorkflowStore>(), p.GetService<ISkillBlocks>() ?? NoSkillBlocks.Instance,
                p.GetRequiredService<IGraphModelPort>(), p.GetRequiredService<AgentLaunchStart>(), p.GetService<IResourceProvisioner>())
            {
                PrResolver = new SkillPrResolver(p.GetService<IPullRequests>(), p.GetService<IForgeRepos>()),
                ResultFolders = p.GetService<ISkillResultFolders>(),
            },
            ActivatorUtilities.CreateInstance<SkillNodeWatching>(p),
            // #4915: a 'run_skill' node's launch and result watch
            new SkillPublicationWatching(p.GetRequiredService<IPrHead>(), p.GetRequiredService<AgentRuntimeOptions>(), p.GetRequiredService<TimeProvider>(),
                p.GetService<IForgeRepos>(), p.GetService<IPullRequests>())))
        .AddSingleton(static p => new AgentNodeFiles(p.GetRequiredService<ILaunchFiles>(), p.GetRequiredService<Core.Sandbox.Denials.IDenialFiles>()))
        .AddSingleton<IAgentNodeRuntime, AgentNodeRuntime>().AddSingleton<AgentNodeActivities>()
        .AddSingleton<AgentTimerActivities>().AddSingleton<CardSeatActivities>()
        .AddSingleton<WorkerActivities>();
    }

    // with no index registered the answer is "not known"
    private static async ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> ClosedScoped(IServiceProvider provider, IReadOnlyList<string> prs,
        CancellationToken cancellationToken)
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
