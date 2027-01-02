using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Host.ContextVectors;
using Aw.Sindri.Host.Memory;
using Aw.Sindri.Host.Server;

namespace Aw.Sindri.Host.Registration;

/// <summary>Registers the Host's own types: the shutdown port, the exit-code sink, the command catalog, the serve port, and serve's background services.</summary>
internal static class SindriHostServiceCollectionExtensions
{
    /// <summary>Adds the process shutdown (also as IShutdown), the exit code, the command catalog and the projector.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddSindriHost(this IServiceCollection services) => services
        .AddSingleton<ProcessShutdown>()
        // 'sindri remote connect' prints the tunnel's changes (Ph11)
        .AddSingleton<RemoteLink.TunnelWatcherSwitch>()
        .AddSingleton<Core.Tunnel.ITunnelWatcher>(static sp => sp.GetRequiredService<RemoteLink.TunnelWatcherSwitch>())
        .AddScoped(static sp =>
            new RemoteLink.LinkPieces(sp.GetRequiredService<Aw.RemoteLink.Core.ISshTransport>(), sp.GetRequiredService<Aw.RemoteLink.Core.ILinkHttp>(),
                sp.GetRequiredService<Aw.RemoteLink.Core.ILinkKeys>(), sp.GetRequiredService<Aw.RemoteLink.Core.ISindriAnswers>()))
        .AddScoped<Core.Tunnel.IHostTunnel, RemoteLink.LinkTunnel>()
        .AddSingleton<IShutdown>(static sp => sp.GetRequiredService<ProcessShutdown>())
        .AddSingleton<IExitCode, ProcessExitCode>()
        .AddSingleton<ICommandCatalog, CommandCatalog>()
        // the packet rules live in Aw.Packets.Core; Features is at its project limit
        .AddSingleton<Core.Missions.IMissionPlanReader, Missions.MissionPlanReader>()
        .AddSingleton<Projector>()
        // a session's Projects answer is fenced like sindri_projects' (the fence is in Mcp; Endpoints cannot name it)
        .AddSingleton<Endpoints.IProjectFencing, Mcp.ProjectFencing>()
        .AddSingleton<Endpoints.IRunFencing, Mcp.RunFencing>()   // and a run's outcome sentence
        .AddSingleton<Endpoints.IMemoryFencing, Mcp.MemoryFencing>()   // a session memory read is fenced like the memory tools answers
                                                                       // a session's todo text, a piped CLI's and the ledger's todo events are fenced (todo spec §4.4)
        .AddSingleton<Endpoints.ITodoFencing, Mcp.TodoFencing>()
        .AddSingleton<Endpoints.ISessionFencing, Mcp.SessionFencing>()   // a session's titles are fenced like on the board
        .AddSingleton<Endpoints.IReviewFencing, Mcp.ReviewFencing>()   // a session's Reviews list is fenced the same way
        .AddSingleton<Endpoints.IProposalFencing, Mcp.ProposalFencing>()   // a proposal's text is model output (#4219)
        .AddSingleton<Endpoints.IWorkshopFencing, Mcp.WorkshopFencing>()   // what a started app printed (issue 7047)
        .AddSingleton<Endpoints.IWorkflowWaitFencing, Mcp.WorkflowWaitFencing>()
        .AddSingleton<Endpoints.ILibraryDocFencing, Mcp.LibraryDocFencing>()   // and a design doc's title, path and error text
                                                                               // and the Linear issue list's titles and names
        .AddSingleton<Endpoints.IBoardFencing, Mcp.BoardFencing>()
        .AddSingleton<Endpoints.IHomeFencing, Mcp.HomeFencing>()
        .AddSingleton<Endpoints.ILinearIssueFencing, Mcp.LinearIssueFencing>()
        .AddSingleton<ScheduleInputs>()
        // Settings, Connections, Linear asks Linear about a pasted key
        .AddScoped<Features.LinearConnection.ILinearKeyChecks>(static sp =>
            new IndexSources.LinearKeyChecks(sp.GetRequiredService<Core.Profile.IProfileSource>(), sp.GetRequiredService<Context.Core.Facade.IContextEngine>(),
                IndexSources.LinearTeamReader.Create))
        // the Linear feed, viewer and lookups read with the connected Linear connection first (#2508)
        .AddSingleton<Context.Core.Linear.ILinearReadCredential>(static sp =>
            new IndexSources.LinearReadCredential(sp.GetRequiredService<Core.Connections.IConnectionCredentials>(),
                sp.GetRequiredService<Core.Secrets.ISecretPointers>()))
        // the GitHub feed `index sync` picks up through the record-feed catalog
        .AddSingleton<Context.Core.Sync.IExternalRecordFeeds>(static sp =>
            new IndexSources.GitHubRecordFeeds(sp.GetRequiredService<Core.Connections.IConnectionCredentials>(),
                sp.GetRequiredService<Core.Secrets.ISecretPointers>(), sp.GetRequiredService<Connectors.Core.GitHub.IGitHubConnectorFactory>(),
                    IndexSources.GitHubReaders.Create, sp.GetRequiredService<Core.Forge.IRepoOrigins>()))
        // the Slack feed, present only when the profile lists channels, a workspace and a token that resolves
        .AddSingleton<Context.Core.Sync.IExternalRecordFeeds>(static sp =>
            new IndexSources.SlackRecordFeeds(sp.GetRequiredService<Core.Connections.IConnectionCredentials>(),
                sp.GetRequiredService<Connectors.Core.Slack.ISlackConnectorFactory>(), IndexSources.SlackReaders.Create,
                    sp.GetRequiredService<Core.Secrets.ISecretPointers>()))
        .AddMemoryEmbedder()   // memory's embedding port over the same pinned model (agent-first PR 13)
        .AddContextVectors()   // Context's query embedder and vector scan over Aw.Embeddings (owned-index spec §9.2)
        .AddScoped<CodeIndexHost.ICodeIndexScopeSource, CodeIndexHost.ProfileCodeIndexScopeSource>()
        // Context reads the index through the CodeIndex facade (S-9); replaces the no-index default (TryAdd in AddContextFeatures)
        .AddScoped<Context.Core.Symbols.ICodeSymbolSource, CodeIndexHost.CodeIndexSymbolSource>()
        // Context reads the stored symbol embeddings through the CodeIndex facade (the concept glossary); replaces the no-vectors default (TryAdd in AddContextFeatures)
        .AddScoped<Context.Core.Glossary.ISymbolVectors, CodeIndexHost.CodeIndexSymbolVectors>()
        .AddScoped<IValidator<Sandbox.SandboxGhReadRequest>, AcceptAllValidator<Sandbox.SandboxGhReadRequest>>()
        .AddCommand<Sandbox.SandboxGhReadRequest, Sandbox.SandboxGhReadResponse, Sandbox.SandboxGhReadRunner>();

    /// <summary>
    /// Adds the remote port (boards PR 13): the endpoint Kestrel watches, the listener over it, the pairing cap, the last-seen throttle and the page's files.
    /// The port is AW_SINDRI_REMOTE_PORT; with none named it is 7411, or a free port when that one is taken. Serve opens it (RemoteStart).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads AW_SINDRI_REMOTE_PORT and AW_SINDRI_REMOTE_HOST.</param>
    /// <param name="home">The state directory, where the port it opened is recorded.</param>
    /// <param name="startChild">Makes the start info of a child process; passed in so this namespace doesn't depend back on the composition.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddSindriRemote(this IServiceCollection services, Func<string, string?> environment, string home,
        Func<string, IEnumerable<string>?, System.Diagnostics.ProcessStartInfo> startChild)
    {
        var port = Core.Remote.RemotePorts.From(environment);
        var portFile = Path.Combine(home, Remote.RemoteListenerOptions.PortFileName);
        var options = new Remote.RemoteListenerOptions(port, Core.Remote.RemotePorts.Named(environment), environment(Remote.RemoteListener.TargetVariable),
            portFile);
        return services
            .AddSingleton<Remote.RemoteEndpointSource>()
            .AddSingleton<Core.Remote.IRemoteListener>(sp =>
                new Remote.RemoteListener(sp.GetRequiredService<Remote.RemoteEndpointSource>(), sp, sp.GetRequiredService<TimeProvider>(), options))
            .AddSingleton<Remote.RemotePairLimiter>().AddSingleton<Remote.RemotePairAttempts>()
            .AddSingleton<Remote.RemoteRoutes>()
            .AddSingleton<Remote.RemoteLastSeen>()
            .AddSingleton<Core.Remote.IRemoteAppAssets, Remote.BuiltInRemoteApp>()
            .AddSingleton<Remote.ISleepGuard>(_ =>
                new Remote.SystemSleepGuard(Daemon.ProcessDaemonTool.Over(startChild), startChild, OperatingSystem.IsMacOS()))
            .AddSingleton<Remote.SleepHoldState>()
            .AddSingleton<Core.Remote.ISleepPlanner, Remote.SleepPlanner>()
            .AddScoped<Core.Doctor.IDoctorChecks>(sp =>
                new Remote.RemoteDoctorChecks(sp.GetRequiredService<Core.Remote.IPairedDeviceStore>(), Remote.RemoteListenerOptions.Recorded(portFile, port),
                    Remote.LoopbackPortProbe.Answers,
                // the 'remote' rows
                OperatingSystem.IsMacOS() ? Daemon.LaunchdPlist.PathUnder(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) : null,
                    sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<Core.Remote.ISleepPlanner>()));
    }

    /// <summary>
    /// Adds what only 'sindri serve' runs: the port it chooses before it binds (and the check that refuses to start without
    /// it), the scheduler, the projector loop, the profile watch and the lease renewer.
    /// </summary>
    /// <param name="services">The service collection (already composed).</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddSindriServe(this IServiceCollection services) => services
        .AddSingleton<ServePort>()
        .AddSingleton<EndpointRecord>()   // one lock for the lease renewer's and the Temporal watch's control.json writes
        .AddSingleton<TemporalWatch>()
        .AddHostedService<ServeListenerCheck>()
        .AddHostedService<Remote.RemoteStart>()   // the remote port opens whenever serve runs, unless a person turned it off (issue 5561)
        .AddHostedService<Remote.StayAwakeHost>()   // no idle sleep while the remote port is open and the computer is on power
        .AddHostedService<QueuedClockStart>()   // the queued count starts at serve start (#3480)
        .AddHostedService<SourceSyncClockStart>()   // the source look's first-pass limit counts from serve start (#3832)
        .AddHostedService<SchedulerHost>()
        .AddHostedService<ProjectorHost>()
        .AddHostedService<JobRecoveryHost>()
        .AddHostedService<WorkshopHost>()   // ends the apps a crashed Sindri left, and the open ones when it stops (issue 7047)
        .AddHostedService<ToolkitRecoveryHost>()
        .AddHostedService<ToolkitAdoptionHost>()
        .AddHostedService<GraphRunRecoveryHost>()
        .AddHostedService<WorkflowResumeRecoveryHost>()
        .AddHostedService<WaitingNoticeHost>()   // tells the owner about rows that have waited 20 s (#3026)
                                                 // the queued triage dispatches and their waits run here, off the request that posted the question (Boards PR 7)
        .AddHostedService<InboxTriageDispatchHost>()
        .AddHostedService<RunItemRepairHost>()
        .AddHostedService<CardWakeDeliveryHost>()   // waiting card messages (issue 6030)
        .AddHostedService<BoardRunOutcomesHost>()   // Auto-move of runs that ended while nothing could move their card (issue 5567)
        .AddHostedService<AnswerRerunHost>()   // the re-run an answer asked for, when the finish could not start it (issue 6370)
        .AddHostedService<LostSessionsHost>()
        .AddHostedService<SessionUsageHost>()
        .AddHostedService<ServeLogHost>()   // serve.log stays within its size limit (issue 7354)
        .AddHostedService<WorktreeSizeHost>()   // the worktree list's folder sizes (issue 5042)
        .AddHostedService<WorktreeStateHost>()   // and its tree states (issue 6005)
        .AddHostedService<ReviewHeadHost>()   // the Reviews list's CI, read from the forge behind the list (#5996)
        .AddHostedService<ProfileWatch>()
        .AddSingleton<IFolderWatch, FileFolderWatch>().AddSingleton<NoteFolder>().AddSingleton<NotePasses>().AddSingleton<TodoEventTail>()
        .AddHostedService<TodoNoteWatch>()
        .AddHostedService<SessionCollectorHost>()
        .AddHostedService<ContextWarmHost>()
        .AddHostedService<SpendWarmHost>()
        .AddHostedService<LauncherHost>()
        .AddHostedService<MateHost>()   // the Mate comes back after a control plane restart (issue 5966)
        .AddHostedService<LeaseRenewer>();
}
