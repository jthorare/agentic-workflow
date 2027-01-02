using System.Text.Json;
using Aw.Kernel.Ids;
using Aw.Redaction;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Challenges;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.OAuth;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.EngineReads;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Docs;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Judge;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Leftovers;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Locks;
using Aw.Sindri.Core.Mcp;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.ModelHistory;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Denials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Toolkits;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Core.Workflow.Blocks;
using Aw.Sindri.Core.Workflow.Engine.Effects;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Auth;
using Aw.Sindri.Infrastructure.Challenges;
using Aw.Sindri.Infrastructure.Checks;
using Aw.Sindri.Infrastructure.Connections;
using Aw.Sindri.Infrastructure.Connections.Polling;
using Aw.Sindri.Infrastructure.Control;
using Aw.Sindri.Infrastructure.Deploy;
using Aw.Sindri.Infrastructure.Evidence;
using Aw.Sindri.Infrastructure.Evolve;
using Aw.Sindri.Infrastructure.Forge;
using Aw.Sindri.Infrastructure.Judge;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Lease;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Leftovers;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Infrastructure.Mcp;
using Aw.Sindri.Infrastructure.Memory;
using Aw.Sindri.Infrastructure.Messages;
using Aw.Sindri.Infrastructure.Notifications;
using Aw.Sindri.Infrastructure.PhonePush;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Infrastructure.Resources;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Skills;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Toolkits;
using Aw.Sindri.Infrastructure.Views;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Workflow.Code;
using Aw.Sindri.Infrastructure.Worktrees;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>Registers Aw.Sindri.Infrastructure's adapters and settings. A second technology for a port gets its own AddSindri&lt;Tech&gt;Infrastructure method.</summary>
public static partial class SindriInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the Sindri adapters (SQLite ledger, lease and views, YAML profile and recipes, files, the process probe, process ancestry, git repo resolution, secret pointers, the Aw.Redaction text scrubber, the claude CLI and the providers' MCP files) and their settings.</summary>
    /// <param name="services">The service collection.</param>
    /// <remarks>The profile and approval adapters take the package's AwJson options, which Compose registers.</remarks>
    /// <param name="environment">Reads an environment variable (Environment.GetEnvironmentVariable in Program.cs, a lambda in tests).</param>
    /// <param name="secrets">The process's one resolver (<see cref="CreateSecretPointers"/>): a write through the container then clears what every reader remembers.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddSindriInfrastructure(this IServiceCollection services, Func<string, string?> environment, ISecretPointers secrets)
    {
        var settings = SettingsFromEnvironment.Read(environment);
        return services
            .AddSingleton(settings)
            .AddSingleton(secrets)
            .AddSindriSessions(environment, settings)
            .AddSingleton<Core.Sessions.IRexWallSync>(new Boards.RexCliWallSync(new ProcessToolRunner(), environment))
            .AddSingleton<Core.Sessions.IRexWallRestore>(new Boards.RexCliWallRestore(new ProcessToolRunner(), environment))
            .AddSindriLauncher(environment, settings)
            .AddSindriAdapters(environment)
            .AddAgentRuntimeAdapters()
            .AddSindriMcp(environment)
            .AddSecretInfrastructure()
            .AddProfileEditing(environment)
            .AddLeftoverInfrastructure()
            .AddScopingInfrastructure()
            .AddJudgeInfrastructure(environment)
            .AddHomeReaders(environment)
            .AddCommandGate()
            .AddScopeWatch()
            .AddSkillBlocks(environment)
            .AddSingleton<Core.Reviews.IReviewSummaries, Reviews.FileReviewSummaries>()
            .AddReadiness()
            .AddFixProofAdapters(environment)
            .AddSingleton<Core.Reviews.IFixTaskFiles, Reviews.FixTaskFiles>()
            .AddSingleton<Core.Reviews.IReviewActionRunner>(new Reviews.ShellReviewActionRunner(new ProcessToolRunner()))
            .AddSingleton<Core.Reviews.IFixSessions>(sp =>
                new Reviews.GitFixSessions(sp.GetRequiredService<Core.Sessions.ISessionSnapshot>(), new ProcessToolRunner()))
            .AddSingleton<Core.Reviews.IReviewPages, Reviews.FileReviewPages>()
            .AddSingleton<Core.Reviews.IReviewEvidence>(_ => new Reviews.FileReviewEvidence(environment))
            .AddSingleton(_ => new Todos.NoteLinkCounter(new SandboxProcesses()))
            .AddSingleton<Core.Todos.Note.ITodoNoteDisk>(sp => new Todos.FileTodoNoteDisk(sp.GetRequiredService<Todos.NoteLinkCounter>()))
            .AddSingleton<Core.Todos.Note.ITodoNoteFiles>(sp =>
                new Todos.FileTodoNoteFiles(sp.GetRequiredService<ISindriHome>(), sp.GetRequiredService<TimeProvider>(),
                    sp.GetRequiredService<Todos.NoteLinkCounter>()));
    }

    /// <summary>SB-3a: what 'session wrap --limits' watches a session's systemd scope through (systemctl --user and the cgroup files).</summary>
    private static IServiceCollection AddScopeWatch(this IServiceCollection services) => services.AddScopeWatch(OperatingSystem.IsMacOS());

    /// <summary>The scope watch with its platform chosen by <paramref name="mac"/>: systemd and cgroup files, or (macOS) the process-group files.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="mac">Whether this is macOS.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddScopeWatch(this IServiceCollection services, bool mac) =>
        services.AddScopePorts(mac).AddSingleton<IHeavyLockSweep>(static sp => new HeavyLockSweep(sp.GetRequiredService<TimeProvider>()))
            // SB-4b: the launcher's denials folder
            .AddSingleton<IDenialFiles>(static sp =>
                new DiskDenialFiles(sp.GetRequiredService<LauncherOptions>().LaunchDirectory, sp.GetRequiredService<JsonSerializerOptions>()))
            .AddSingleton<ISessionSandboxes>(static sp => new DiskSessionSandboxes(
                // SB-6a: a session row's sandbox
                sp.GetRequiredService<LauncherOptions>().LaunchDirectory, sp.GetRequiredService<JsonSerializerOptions>(), sp.GetRequiredService<ICgroupStats>(),
                    PlatformSandboxServiceCollectionExtensions.SliceRelativePath(OwnUid.Read())));

    /// <summary>systemd and cgroup files on Linux; on macOS (SB-9c) the process group's files, one object for the scope control and the memory kills.</summary>
    private static IServiceCollection AddScopePorts(this IServiceCollection services, bool mac) => mac
        ? services
            .AddSingleton(static sp => new ProcessGroupScopeControl(ProcessGroupFiles.Directory(sp.GetRequiredService<LauncherOptions>().LaunchDirectory)))
            .AddSingleton<IScopeControl>(static sp => sp.GetRequiredService<ProcessGroupScopeControl>())
            .AddSingleton<IMemoryKills>(static sp => sp.GetRequiredService<ProcessGroupScopeControl>())
            .AddSingleton<IScopeRelease>(static sp => sp.GetRequiredService<ProcessGroupScopeControl>())
            .AddSingleton<ICgroupStats>(static _ => new ProcessGroupStats(new SandboxProcesses(), footprint: new LibprocPhysFootprint()))
        : services.AddSingleton<IScopeControl>(static _ => new SystemctlScopeControl(new SandboxProcesses())).AddSingleton<ICgroupStats, CgroupFiles>();

    /// <summary>Engine P8: the diff signal of an agent run (git) and an agent session's end and spend (the ledger).</summary>
    private static IServiceCollection AddAgentRuntimeAdapters(this IServiceCollection services) =>
        services
            .AddSingleton<IPrHead, GitPrHead>()
            .AddSingleton<IRunDiff, GitRunDiff>()
            .AddSingleton<IRunBranches, GitRunBranches>()
            .AddSingleton<IWorkspaceRebase, GitWorkspaceRebase>()
            .AddSingleton<IDiffContent, GitDiffContent>()
            .AddSingleton<IOutgoingCommits, GitOutgoingCommits>()
            .AddSingleton<IBranchChanges, GitBranchChanges>()
            .AddSingleton<IAgentSessions, LedgerAgentSessions>()
            .AddSingleton<IRunSuspensions, LedgerRunSuspensions>()
            .AddSingleton<ILearnHistory, LedgerLearnHistory>()
            .AddSingleton<ILaunchOwners, LedgerLaunchOwners>()
            .AddSingleton<IPrepareSource, GitPrepareSource>()
            // <real home>/cache/prepare/<key>/ (sandbox spec 3.8)
            .AddSingleton<IPrepareCache>(sp =>
                new FilePrepareCache(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "cache", "prepare"), new ProcessToolRunner()))
            .AddSingleton<ICheckCommands>(sp =>
                new ToolCheckCommands(new ProcessToolRunner(), sp.GetRequiredService<ITextScrubber>(), sp.GetRequiredService<TimeProvider>()));

    /// <summary>The judge Steps' port over the judge program (deps.yaml Sindri to Judge, kind cli); the judge's store is Sindri's own, under its home.</summary>
    private static IServiceCollection AddJudgeInfrastructure(this IServiceCollection services, Func<string, string?> environment) =>
        services
            .AddSingleton<IJudgeChoice>(sp =>
                new JudgeCliChoice(new ProcessToolRunner(), environment, Path.Combine(sp.GetRequiredService<SindriSettings>().Home, "judge")))
            .AddSingleton<IModelPickJudge>(sp =>
                new JudgeCliModelPick(new ProcessToolRunner(), environment, Path.Combine(sp.GetRequiredService<SindriSettings>().Home, "judge")));

    /// <summary>
    /// The read of the box's aw-meta team (home spec §3.3; deps.yaml Sindri to Meta, kind cli), meta.db opened read-only in front (D12), the owner-answer write and the 'meta_gate_run' bridge (merge-check, gate-run, merge-run).
    /// </summary>
    private static IServiceCollection AddHomeReaders(this IServiceCollection services, Func<string, string?> environment) =>
        services.AddSingleton<IMetaOwnerAnswerer>(_ => new Home.AwMetaOwnerAnswerer(new ProcessToolRunner(), environment))
            .AddSingleton<IMetaTeamReader>(_ =>
                new Meta.MetaDbReader(SettingsFromEnvironment.StateRoot(environment), new Home.AwMetaTeamReader(new ProcessToolRunner(), environment)))
            .AddSingleton<IMetaGatePort>(sp => new Meta.AwMetaGateRunner(new ProcessToolRunner(), sp.GetRequiredService<IApprovedProfile>(), environment));

    private static IServiceCollection AddScopingInfrastructure(this IServiceCollection services) =>
        services.AddSingleton<IForgeRepos>(sp => new GitForgeRepos(new ProcessToolRunner(), sp.GetRequiredService<EffectiveForge>()))
            .AddSingleton<IBranchTips>(static _ => new GitBranchTips(new ProcessToolRunner()))   // 'open_draft_pr' (issue 6266) reads the branch it pushes
            .AddSingleton<IRepoOrigins>(static sp => new GitRepoOrigins(new ProcessToolRunner(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IRunArea, DiskRunArea>();

    /// <summary>The secret pointers, the worktree and tracked-file adapters, and the workflow graph store.</summary>
    private static IServiceCollection AddRecipeAdapters(this IServiceCollection services, Func<string, string?> environment) => services
            // the latter is the collision radar's diff and status read (#5511 PR 4)
            .AddSingleton<ITrackedFiles, GitTrackedFiles>().AddSingleton<IWorktreeChanges, GitWorktreeChanges>()
            .AddSingleton<Core.Attachments.IAgentScreen, Attachments.AgentScreen>()
            // per-run worktrees (engine spec §6.5)
            .AddSingleton<Core.Attachments.IAttachmentStore>(static sp => new Attachments.FileAttachmentStore(sp.GetRequiredService<ISindriHome>().Path))
            .AddSingleton<IWorktrees, GitWorktrees>()
            // D13: the worktrees 'sindri worktree' made, a file under <home>/worktrees
            .AddSingleton<IWorktreeRegistry>(static sp =>
                new ForgettingWorktreeRegistry(new FileWorktreeRegistry(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "worktrees", "registry.json")),
                    sp.GetRequiredService<IWorktreeStates>()))
            // #5249: local triage decisions, clientId receipts and on-call intake baseline/dedup
            .AddSingleton<ILinearTriageStore>(static sp =>
                new Linear.FileLinearTriageStore(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "linear", "triage-state.json")))
            // issue 5042: folder sizes measured in the background, in memory
            .AddSingleton<IWorktreeSizes>(static sp => new WorktreeSizeCache(sp.GetRequiredService<TimeProvider>()))
            // serve.log stays within its size limit (issue 7354)
            .AddSingleton<IServeLog, ServeLogRotation>()
            .AddSingleton<IWorktreeStates, WorktreeStateCache>()   // issue 6005: tree states in memory, git behind the list
            .AddSingleton<IBuildOutput, SdkBuildOutput>()   // issue 7651: the build output of finished worktrees
            .AddSingleton<IWorktreeInspector, GitWorktreeInspector>()   // D13: git status, merged branches, orphans and the process scan, read-only
                                                                        // #5252: resume switch + live git HEAD reader
            .AddSingleton<Core.Graph.Resume.IWorkflowResumeSwitch>(new WorkflowResume.EnvWorkflowResumeSwitch(environment))
            .AddSingleton<Core.Graph.Resume.IWorktreeBranchReader, GitWorktreeBranchReader>()
            // workflow graphs and their revisions (#2258, PR 5): workflow and workflow_revision in ledger.db
            .AddSingleton<IWorkflowStore, SqliteWorkflowStore>()
            // workflow runs and node runs (#2258, PR 6): workflow_run and workflow_node_run in ledger.db
            .AddSingleton<IWorkflowRunStore, SqliteWorkflowRunStore>()
            .AddSingleton<IFrozenRunBudgets, SqliteFrozenRunBudgets>()    // the token budget a run started with (#4550): workflow_run.token_budget
            .AddSingleton<IWorkflowDocs, WorkflowDocs.ShippedWorkflowDocs>()   // workflow_docs: the pages embedded in the binary
                                                                               // which run an agent node's session belongs to: the loop guard and the inherited board card (boards REQ-9)
            .AddSingleton<IGraphLaunchRuns, LedgerGraphLaunchRuns>()
            .AddSingleton<IGraphBlockCatalog, EmptyGraphBlockCatalog>() // no graph blocks until PR 6 and 9
                                                                        // provisioned resources (agent-first PR 14): the files under <home>/resources
            .AddSingleton<IResourceFiles>(static sp => new ResourceFiles(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "resources")))
            .AddSingleton(static sp =>
                new ResourceProvisioner(new ResourceStore(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "resources")),
                    sp.GetRequiredService<LedgerDatabase>(), sp.GetRequiredService<TimeProvider>()))
            // makes an owner's resources exist before a run and books them in ledger.db
            .AddSingleton<IResourceProvisioner>(static sp => sp.GetRequiredService<ResourceProvisioner>())
            .AddSingleton<IMemoryStore, SqliteMemoryStore>()       // memory stores and facts (agent-first PR 13): memory and memory_fact in ledger.db
                                                                   // messages.db (messages spec §8.1): its own file and migrations, Slack text, never a ledger view
            .AddSingleton<MessagesDatabase>().AddSingleton<IMessagesStore, SqliteMessagesStore>()
            .AddSingleton<ILinkRows, NoLinkRows>()   // the rows links resolve to (messages spec §9.3, M1g): none until Home's row store (home_rows) lands
                                                     // Messages' Slack Web API (spec §5.3): one rate budget, no redirects
            .AddSingleton<SlackRateBudget>()
            .AddSingleton<ISlackClient>(sp =>
                new SlackWebClient(sp.GetRequiredService<Secrets.TokenHttp>().Direct,
                    SlackWebSettings.From(environment,
                        sp.GetRequiredService<SindriSettings>().Home), sp.GetRequiredService<SlackRateBudget>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IToolkitCalls, SqliteToolkitCalls>()       // toolkit call log (agent-first PR 16): toolkit_call in ledger.db
            .AddSingleton<ToolkitCallLog>()
            .AddSingleton<Core.Graph.Timers.ICommandReceipts, SqliteCommandReceipts>()   // issue 5555: command_gate receipts and agent timers, in ledger.db
            .AddSingleton<Core.Graph.Timers.IWorkflowTimers, SqliteWorkflowTimers>()
            .AddSingleton<IGraphSeenStore, SqliteSeenStore>()      // what 'only_new' nodes have passed on (agent-first PR 9): workflow_seen in ledger.db
                                                                   // the 'http' block's client: only 'workflow.http.hosts'
            .AddSingleton<IGraphHttpPort>(static sp =>
                new GraphHttpClient(GraphHttpHandler.Create(), ct => GraphHttpClient.HostsOf(sp.GetRequiredService<IApprovedProfile>(), ct)))
            .AddSingleton<ICodeCompiler, CodeCompiler>().AddSingleton<ICodeCheck, CodeChecker>()   // the 'code' block's Roslyn compiler (agent-first PR 9c)
                                                                                                   // compiled assemblies by sha256 of the code and the reference set
            .AddSingleton(static sp =>
                new CompiledCodeCache(sp.GetRequiredService<ICodeCompiler>(), Path.Combine(sp.GetRequiredService<SindriSettings>().Home, "code-cache"),
                    sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<ICodeRunPort>(sp => new SandboxedCodeRunner(
                sp.GetRequiredService<CompiledCodeCache>(), sp.GetRequiredService<IApprovedProfile>(), sp.GetRequiredService<ISandbox>(),
                () => BoxHostFacts.Read(environment, sp.GetRequiredService<SindriSettings>().Home, sp.GetRequiredService<ISandboxMachine>()),
                // runs the runner beside 'sindri' in the process sandbox
                Path.Combine(sp.GetRequiredService<SindriSettings>().Home, "code-runs"), Path.Combine(AppContext.BaseDirectory, "sindri-code-runner")))
            .AddConnections();

    private static IServiceCollection AddSindriAdapters(this IServiceCollection services, Func<string, string?> environment)
    {
        return services
            .AddSingleton<IIdGenerator, GuidV7Ids>().AddSingleton<IProcessProbe, PosixProcessProbe>()
            // #2221: the tick that truncates the logs
            .AddSingleton<LedgerDatabase>()
            .AddSingleton<IStoreCheckpoints>(static sp =>
                new SqliteStoreCheckpoints([sp.GetRequiredService<SindriSettings>().LedgerPath, sp.GetRequiredService<SindriSettings>().ViewsPath,
                    Path.Combine(sp.GetRequiredService<SindriSettings>().Home, Telemetry.TelemetryDatabase.FileName)]))
            .AddSingleton<SqliteLedger>()
            .AddSingleton<Core.Boards.ICardWakes, Boards.SqliteCardWakes>()
            .AddSingleton<Core.Boards.ICardWakeHistory, Boards.CardWakeHistory>()
            .AddSingleton<ReplyReservations>()
            .AddSingleton<Core.Boards.ICardReplyStore, CardReplyStore>()
            .AddSingleton<Core.Missions.IMissionStore, SqliteMissionStore>()
            .AddSingleton<ILedgerStore>(static sp => sp.GetRequiredService<SqliteLedger>())
            .AddSingleton<ILedgerReader, SqliteLedgerReader>()
            .AddSingleton<IMirroredSequences, SqliteMirroredSequences>()   // API P13: which ledger row mirrors a Temporal event
            .AddSingleton<ILease, SqliteLease>()
            .AddSingleton<ViewsDatabase>()
            .AddSingleton<IViewStore, SqliteViewStore>().AddSingleton<IViewReader, SqliteViewReader>().AddSingleton<IHomeViewReader, SqliteHomeView>()
            .AddSingleton<IDoctorStores, SqliteDoctorStores>()   // first-run spec §3.4: doctor's older-store rows and SQLite guard
                                                                 // the pick's ports read the approved profile and the model-history view
            .AddSingleton<IModelHistory, SqliteModelHistory>()
            .AddSingleton<IModelPickSettings, ProfileModelPickSettings>()
            .AddSingleton<IModelPickHistory, ModelPickHistoryAdapter>()
            .AddSingleton<IJobViews, SqliteJobViews>().AddSingleton<IServicePauses, ViewServicePauses>()
            // the profile, the control plane's endpoint, probe and launcher, the human token and the repo locator: also the CLI's client composition (#3727)
            .AddClientAdapters(environment)
            // #3113: a profile file the source can't read is not a missing one
            .AddSingleton<IProfileFile>(static sp => new SettingsProfileFile(sp.GetRequiredService<SindriSettings>()))
            .AddSingleton<IOldApprovalsCleanup, ApprovalsDirectoryCleanup>()   // #2258 PR 1: run once at start by serve
            .AddSingleton<IBoxLimitsSource>(sp => new HeavyCapSource(environment, sp.GetRequiredService<SindriSettings>().StateDirectory))
            .AddSingleton(static sp => new ProverLabel(sp.GetRequiredService<SindriSettings>().ProverLabelAllowed))
            .AddDoctorChecks(environment)
            .AddSingleton<IPreCommitGit, GitPreCommit>()   // cutover §6.2: the scrub verb, the onboarding hook slot and the doctor read the hook through it
                                                           // #1032: status and doctor compare the running build with bin/cs/current
            .AddSingleton<IBuildStamps>(static _ => new InstalledBuildStamps(AppContext.BaseDirectory))
            .AddSingleton<IProcessAncestry, PosixProcessAncestry>()
            // first-run §3.3: the repo scan's file system
            .AddSingleton<IRepoScanTree>(static _ =>
                new FileRepoScanTree(RealPath.Of(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
                    ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
            // setup-once §5.1: AddRepo's folder checks and the profile's repos[] appender
            .AddSingleton<IRepoInspector, GitRepoInspector>()
            .AddSingleton<IRepoCheckouts, FileRepoCheckouts>()
            .AddSingleton<IProfileRepoWriter, YamlProfileRepoWriter>()
            .AddSingleton<IProfileIndexWriter>(sp =>
                new YamlProfileIndexWriter(sp.GetRequiredService<SindriSettings>(), sp.GetRequiredService<JsonSerializerOptions>(),
                    sp.GetRequiredService<IProfileCache>(), () => HeavyCap.Read(environment, sp.GetRequiredService<SindriSettings>().StateDirectory)))
            .AddSingleton<IProfileSandboxWriter, YamlProfileSandboxWriter>()
            .AddSingleton<IProfileInitializer, FileProfileInitializer>()
            .AddSingleton<ICommandOrigins, LedgerCommandOrigins>()   // engine P4 unit (d): the bridge's causation route
            .AddRecipeAdapters(environment)
            .AddSingleton<IChallenges, ProcessChallenges>()
            .AddSingleton<ISlotWaits>(static sp =>
                new SlotWaitFiles(Path.Combine(sp.GetRequiredService<SindriSettings>().StateDirectory, "locks"), sp.GetRequiredService<IProcessProbe>()))
            .AddSingleton<IHostLoad>(static sp =>
                new HostLoadReader(HostCounters.Read, sp.GetRequiredService<ISlotWaits>().WaitingJobs, sp.GetRequiredService<TimeProvider>()))
            .AddSingleton(sp => HeavyLockSettings.Read(environment, sp.GetRequiredService<SindriSettings>().StateDirectory))
            .AddSingleton<IHeavySlots, DirectoryHeavySlots>()
            // issue 3787: the evolve proposals in the ledger
            .AddToolkitInfrastructure(environment)
            .AddTunnelInfrastructure(environment)
            .AddSingleton<IProposalStore, SqliteProposalStore>()
            // boards PR 13: paired devices
            .AddSingleton<IHarnessVersions, CommandHarnessVersions>()
            .AddSingleton<Core.Remote.IPairedDeviceStore, Remote.SqlitePairedDeviceStore>()
            .AddSingleton<Core.Remote.IRemoteEntropy, Remote.CryptoRemoteEntropy>()
            // engine P6 unit (c): the only OS notifiers (README X5, X50)
            .AddSingleton<IOsNotifier>(static sp =>
                OperatingSystem.IsLinux() ? new NotifySendNotifier(NotifierCommand.OnPath,
                    NotifierCommand.UiBinary(Environment.GetEnvironmentVariable,
                        AppContext.BaseDirectory)) : new OsascriptNotifier(
                            OperatingSystem.IsMacOS(), NotifierCommand.OnPath, NotifierCommand.UiBinary(Environment.GetEnvironmentVariable,
                            AppContext.BaseDirectory), sp.GetRequiredService<ILogger<OsascriptNotifier>>()))
            .AddSingleton<IDeskNotices, FileDeskNotices>()           // engine P6 unit (c): notifications.jsonl
            .AddSingleton<IWaitingMarks, FileWaitingMarks>()   // #3026: each waiting row is told once, also after a restart
            .AddSingleton<ITextScrubber>(new RedactingScrubber(Redactor.Default))
            .AddSingleton<ISecretFinder>(new RedactingSecretFinder(Redactor.Default))
            // Boards PR 9: Tier-2 self-heal drafts
            .AddSingleton<Core.Health.ISelfHealDrafts>(static sp =>
                new Health.FileSelfHealDrafts(Path.Combine(sp.GetRequiredService<SindriSettings>().StateDirectory, "self-heal", "drafts")));
    }

    /// <summary>The doctor's adapter-backed check sets.</summary>
    private static IServiceCollection AddDoctorChecks(this IServiceCollection services, Func<string, string?> environment)
        => services
            .AddScoped<IDoctorChecks, TokenFileDoctorChecks>()
            .AddScoped<IDoctorChecks, CloudSyncHomeDoctorChecks>()   // #3951: `home:cloud-sync`
            .AddScoped<IDoctorChecks, ServePriorityDoctorChecks>()   // #6171: `serve:priority`
            .AddScoped<IDoctorChecks, DeployDoctorChecks>()
            // cutover §3.1: `setup:ui-evidence`
            .AddScoped<IDoctorChecks>(_ => new UiEvidenceDoctorChecks(environment, Environment.ProcessPath, new ProcessToolRunner()))
            // agent-first PR 14: the `resources` row
            .AddScoped<IDoctorChecks>(static sp =>
                new ResourceDoctorChecks(sp.GetRequiredService<IResourceFiles>(), sp.GetRequiredService<ResourceProvisioner>()))
            // #1111: `setup:banners`
            .AddScoped<IDoctorChecks>(static _ =>
                new BannerDoctorChecks(OperatingSystem.IsMacOS(), static () =>
                    NotifierCommand.OnPath("terminal-notifier"), OperatingSystem.IsLinux(), static () => NotifierCommand.OnPath("notify-send")))
            .AddPhonePush();

    /// <summary>The claude CLI and the providers' MCP config files, with their settings.</summary>
    private static IServiceCollection AddSindriMcp(this IServiceCollection services, Func<string, string?> environment)
        => services
            .AddSingleton(McpSettings.Read(environment))
            .AddSingleton<IClaudeCli, ProcessClaudeCli>()
            .AddSingleton<IMcpAutoSwitch>(new EnvironmentMcpSwitch(environment))
            .AddSingleton<IProviderHost, ProviderHost>()
            .AddSingleton<IProviderFiles, ProviderConfigFiles>();

    // What an old `onyx up` left on the box (docker by compose label, one keychain entry): `onyx down --purge` and the doctor's leftover row.
    private static IServiceCollection AddLeftoverInfrastructure(this IServiceCollection services) => services
        .AddSingleton<IPurgeDocker>(static _ => new ToolPurgeDocker(new ProcessToolRunner()))
        .AddSingleton<IPurgeKeychain>(static _ => new ToolPurgeKeychain(new ProcessToolRunner()))
        .AddSingleton<ILeftoverFiles, DiskLeftoverFiles>()
        // what the last save found out about each Linear key, so Settings' read needs no key lookup
        .AddSingleton<ILinearCheckStore, Linear.FileLinearCheckStore>();

    // 'profile set' (#1740): the in-place key writer and the reader that checks its result before it is written.
    private static IServiceCollection AddProfileEditing(this IServiceCollection services, Func<string, string?> environment)
        => services
            .AddSingleton<IProfileKeyWriter, YamlProfileKeyWriter>().AddSingleton<IProfileListWriter, YamlProfileKeyWriter>()
            .AddSingleton<IProfileTextParser>(sp =>
                new YamlProfileTextParser(sp.GetRequiredService<JsonSerializerOptions>(), () =>
                    HeavyCap.Read(environment, sp.GetRequiredService<SindriSettings>().StateDirectory)));

    // Connections (PR 10a): the store, the keychain secrets, the presets, the loopback sign-in and the token client.
    private static IServiceCollection AddConnections(this IServiceCollection services)
        => services
            .AddSingleton<IConnectionStore, SqliteConnectionStore>()
            .AddSingleton<ICiSourceLookup, GitHubCiSourceLookup>()   // #3534: the starter templates' CI step
            .AddSingleton<IConnectionSecrets>(static sp =>
                new KeychainConnectionSecrets(sp.GetRequiredService<ISecretWriter>(), sp.GetRequiredService<ISecretPointers>(), new ProcessToolRunner()))
            .AddSingleton<IConnectionPresetCatalog, EmbeddedConnectionPresets>()
            .AddSingleton<IEnvironmentReader, ProcessEnvironmentReader>()
            .AddSingleton<IConnectionProbe>(static sp => new HttpConnectionProbe(RedirectingClient(sp)))
            // #4357: a pasted key is checked with its service before it is stored
            .AddSingleton<IKeyCheck>(static sp => new HttpKeyCheck(NoRedirectClient(sp)))
            // first-run decision 13: GitHub's device flow
            .AddSingleton<IOAuthClient>(static sp => new HttpOAuthClient(RedirectingClient(sp), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IDeviceSignIn>(static sp => new GitHubDeviceSignIn(NoRedirectClient(sp), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IMcpConnectionClient>(static sp => new McpConnectionClient(RedirectingClient(sp)))
            .AddSingleton<IConnectionToolPort>(static sp =>
                new ConnectionToolAdapter(sp.GetRequiredService<IConnectionStore>(), sp.GetRequiredService<IConnectionSecrets>(),
                    sp.GetRequiredService<IMcpConnectionClient>(), NoRedirectClient(sp), sp.GetRequiredService<ITextScrubber>()))
            .AddSingleton<IBrowserOpener>(static _ => new BrowserOpener())
            // first-run decisions 13, 14: the gh login and its command: credential
            .AddSingleton<ICommandCredentials>(static _ => new CommandCredentials(new ProcessToolRunner()))
            .AddSingleton<IGitHubCliLogin>(static _ => new GhCliLogin(new ProcessToolRunner()))
            // #2508: the one token order (connection first, profile pointer second) for the github, slack and linear feeds
            .AddSingleton<IConnectionCredentials>(static sp =>
                new ConnectionCredentials(sp.GetRequiredService<IConnectionStore>(), sp.GetRequiredService<IConnectionSecrets>(),
                    sp.GetRequiredService<ISecretPointers>(), sp.GetRequiredService<ICommandCredentials>()))
            // first-run gap 7: the scan's 'known'
            .AddSingleton<IKnownRepos>(static sp =>
                new Connections.GitHub.GitHubKnownRepos(sp.GetRequiredService<IConnectionStore>(), NoRedirectClient(sp),
                    sp.GetRequiredService<IConnectionCredentials>()))
            // #2499: GitHub account + board closed-issue lookup
            .AddSingleton<IGitHubAccount>(static sp =>
                new Connections.GitHub.GitHubConnectionAccount(sp.GetRequiredService<IConnectionStore>(), sp.GetRequiredService<IConnectionPresetCatalog>(),
                    NoRedirectClient(sp), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IConnectionCredentials>()))
            .AddSingleton(static sp =>
                new Connections.GitHub.GitHubClosedIssueReader(sp.GetRequiredService<IConnectionStore>(), NoRedirectClient(sp),
                    sp.GetRequiredService<IConnectionCredentials>(), sp.GetRequiredService<TimeProvider>(), sp.GetService<IProfileSource>()))
            .AddSingleton<Core.Boards.IGitHubIssueStateReader>(static sp => sp.GetRequiredService<Connections.GitHub.GitHubClosedIssueReader>())
            .AddSingleton<Core.Boards.IGitHubIssueTitleReader>(static sp => sp.GetRequiredService<Connections.GitHub.GitHubClosedIssueReader>())
            .AddSingleton<Core.Boards.IGitHubIssueBodyReader>(static sp => sp.GetRequiredService<Connections.GitHub.GitHubClosedIssueReader>())
            .AddSingleton<IPollCursors, SqlitePollCursors>()   // PR 11: poll cursors in ledger.db
            .AddSingleton<IEventPoller>(static sp =>
                new GitHubEventPoller(NoRedirectClient(sp), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<TimeProvider>(),
                    approved: sp.GetService<IApprovedProfile>()))
            .AddSingleton<IEventPoller>(static sp =>
                new LinearEventPoller(NoRedirectClient(sp), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IEventPoller>(static sp =>
                new SlackEventPoller(NoRedirectClient(sp), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IEventPoller>(static sp =>
                new GoogleCalendarPoller(NoRedirectClient(sp), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<ISignInSession>(static sp =>
                new LoopbackSignIn(sp.GetRequiredService<IOAuthClient>(), sp.GetRequiredService<IBrowserOpener>(), TimeSpan.FromMinutes(5),
                    System.Security.Cryptography.RandomNumberGenerator.GetBytes));
}
