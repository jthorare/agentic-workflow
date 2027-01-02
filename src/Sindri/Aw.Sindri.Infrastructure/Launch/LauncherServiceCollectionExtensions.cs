using Aw.Redaction;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Mcp;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Aw.Sindri.Infrastructure.Sandbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Registers the launcher and its parts (API P10a, U7): the tmux and T3 hosts, the configured viewer, the launcher and the box-local setup.</summary>
internal static partial class LauncherServiceCollectionExtensions
{
    internal static IServiceCollection AddSindriLauncher(this IServiceCollection services, Func<string, string?> environment, SindriSettings settings)
    {
        var builtinHashes = LauncherConfigFile.Read(LauncherStartup.Builtins(), user: null).Value.Agents.ToDictionary(static a =>
            a.Id.Value, static a => a.ArgvHash, StringComparer.Ordinal);
        string? BuiltinHash(AgentId id) => builtinHashes.GetValueOrDefault(id.Value);
        return AddUsage(AddMateLaunch(AddTerminalPanes(AddWorktrees(services, environment)), environment, settings), environment, settings)
            // one socket name for the host, the panes and the locator (issue 5792)
            .AddSingleton(TmuxHostOptions.ForHome(settings.Home, settings.StateDirectory))
            .AddSingleton(static sp => new TmuxSessionHost(sp.GetRequiredService<TmuxHostOptions>(), warn: SessionEndWarnings(sp.GetService<ILoggerFactory>())))
            // the launcher service polls it for attached clients (API P10a U9)
            .AddSingleton<ISessionHost>(static sp => sp.GetRequiredService<TmuxSessionHost>())
            .AddSingleton<ISessionPanes>(static sp => sp.GetRequiredService<TmuxSessionHost>())   // the one-off start asks it for the pane (agents spec §15.8)
            .AddSingleton<IWorkFolders, WorkFolders>().AddSingleton<IStartChecks>(_ => new StartChecks(environment))
            // the start and the worktree remove share it (A7)
            .AddSingleton<IStartedSessions>(static sp => new StartedSessions(sp.GetRequiredService<ILedgerStore>(), sp.GetRequiredService<EventFactory>()))
            .AddSingleton<IStartChoices>(static sp => new StartChoicesFile(sp.GetRequiredService<ISindriHome>()))
            .AddSingleton<Core.Worktrees.IOneOffWorktrees>(sp => new Worktrees.OneOffWorktrees(sp.GetRequiredService<Core.Worktrees.IWorktrees>(), environment))
            // issue 5895
            .AddSingleton<Core.SkillCatalog.IAgentSkills>(sp =>
                AgentSkills.For(sp.GetRequiredService<LauncherOptions>().SindriHome, environment,
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
            .AddSingleton<Core.TerminalDelivery.ICardReplyTerminal>(static sp =>
                new Core.TerminalDelivery.ResultFileTerminal(new TmuxCardReplyTerminal(sp.GetRequiredService<TmuxSessionHost>(),
                    sp.GetRequiredService<LauncherOptions>().Home, sp.GetRequiredService<ILaunchFiles>()),
                    sp.GetRequiredService<ILedgerReader>(), sp.GetRequiredService<EventFactory>()))
            .AddSingleton<ISessionNudges>(static sp => new TmuxSessionNudges(sp.GetRequiredService<TmuxSessionHost>(), sp.GetRequiredService<ILaunchFiles>()))
            .AddSingleton<ILaunchTerminal>(static sp => new TmuxLaunchTerminal(sp.GetRequiredService<TmuxSessionHost>()))   // issue 6168
            .AddSingleton<NoSessionHost>()
            .AddSingleton(sp => T3Options(sp, environment))
            .AddSingleton(static sp => new T3Credentials(sp.GetRequiredService<T3Options>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IT3Api>(static sp => new T3McpApi(sp.GetRequiredService<T3Credentials>(), sp.GetRequiredService<T3Options>()))
            .AddSingleton(static sp =>
                new T3SessionHost(sp.GetRequiredService<IT3Api>(), new T3SessionMap(sp.GetRequiredService<T3Options>()), sp.GetRequiredService<T3Options>(),
                    new GitT3RepoIdentities()))
            .AddSingleton<IHostedSessions>(static sp => sp.GetRequiredService<T3SessionHost>())
            .AddSingleton<ILaunchStartup>(sp => new LaunchStartup(() => WarpSweep(sp, environment)))
            .AddSingleton<ITerminalViewer>(sp => new T3AwareViewer(Viewer(sp, environment), sp.GetRequiredService<T3SessionHost>()))
            // 10 s: 'agy models' queries its backend (~4 s)
            .AddSingleton<IModelCatalog>(static _ =>
                new ProbedModelCatalog(ProbedModelCatalog.Readers(static (program, arguments, cancellationToken) => ViewerProcess.Output(program, arguments,
                    TimeSpan.FromSeconds(10), cancellationToken))))
            .AddScoped<ILaunchProbes, LaunchProbeRecorder>()
            .AddScoped<LaunchStopEnd>()
            .AddSingleton(_ => Options(environment, settings))
            .AddSingleton<ILaunchFiles>(static sp =>
                new LaunchFileStore(sp.GetRequiredService<LauncherOptions>(), new StaleSweepSeams(Mac: OperatingSystem.IsMacOS()), sp.GetService<ISlotWaits>(),
                    sp.GetService<TimeProvider>(), sp.GetService<LaunchSecretRegistry>() is { } registry ? registry.Forget : null))
            .AddSingleton<Core.Billing.IExtraUsageStore, Telemetry.NoExtraUsage>()   // the model proxy, when it is on, puts telemetry.db in its place
            .AddSingleton<IAgentTrust>(AgentTrust(environment))
            .AddSingleton(sp => new Launcher(Parts(sp, BuiltinHash)))   // no CardStageLaunches until a stage session can take later turns (GH-5741)
            .AddSingleton<ILauncher>(static sp => sp.GetRequiredService<Launcher>())
            .AddSingleton<ILaunchShutdown>(static sp => sp.GetRequiredService<Launcher>())
            .AddSingleton<IContinuationGuard>(static sp => sp.GetRequiredService<Launcher>())
            .AddSingleton<ILaunchSetup>(sp => new LauncherInit(new LauncherInitParts(sp.GetRequiredService<ReloadingAgentCatalog>(), Detection(sp, environment))
            {
                BuiltinHash = BuiltinHash,
                Approved = Approved(sp),
                Models = sp.GetRequiredService<IModelCatalog>(),
                Timer = sp.GetService<IPartTimer>(),
            }));
    }

    /// <summary>What each agent spent and whether it hit its limit.</summary>
    private static IServiceCollection AddUsage(IServiceCollection services, Func<string, string?> environment, SindriSettings settings) => services
            .AddSingleton<IReadOnlyDictionary<string, IUsageReader>>(UsageReaders(environment, settings))
            .AddSingleton<ICodexLimits>(new CodexLimits(CodexSessionRoots(environment, settings)))
            .AddSingleton<Core.Usage.IUsageLimitReader>(sp =>
                new CodexUsageLeft(CodexSessionRoots(environment, settings)[0], sp.GetRequiredService<TimeProvider>()))
            .AddSingleton(sp =>
                new UsageSpend(sp.GetRequiredService<ReloadingAgentCatalog>(), sp.GetRequiredService<IReadOnlyDictionary<string, IUsageReader>>(),
                    sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<ILaunchSpend>(static sp => sp.GetRequiredService<UsageSpend>())
            .AddSingleton<ILaunchUsage>(static sp => sp.GetRequiredService<UsageSpend>());

    /// <summary>The launch's worktrees (the profile's strategy) and the host commit for a session whose clone's git metadata is read-only.</summary>
    private static IServiceCollection AddWorktrees(IServiceCollection services, Func<string, string?> environment) => services
        .AddSingleton<Core.Worktrees.ILaunchWorktrees>(sp => LaunchWorktreesFor(sp, environment))
        .AddSingleton<Core.Worktrees.IHostGitCommit>(static _ => new Worktrees.HostGitCommit());

    /// <summary>The Centralized Mate's one launch: its secret's hash goes in the launch secrets folder, where the launch files check it (Boards PR 8).</summary>
    private static IServiceCollection AddMateLaunch(IServiceCollection services, Func<string, string?> environment, SindriSettings settings) => services
        .AddSingleton<Core.Instructions.IStandingInstructions>(static sp => new Instructions.FileStandingInstructions(sp.GetRequiredService<ISindriHome>()))
        // the watch's scan scratch files (issue 5730)
        .AddSingleton<IMateScanIndexFactory>(static sp =>
            new Mate.SqliteMateScanIndexFactory(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "mate", "scan")))
        .AddSingleton<IMateCursorStore>(static sp =>
            new Mate.FileMateCursorStore(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "mate", "cursor.json")))
        // which messages of the owner were typed (issue 5668)
        .AddSingleton<IMateReceiptStore>(static sp =>
            new Mate.FileMateReceiptStore(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "mate", "messages.json")))
        // the same for every other session (issue 7040)
        .AddSingleton<ISessionReceiptStore>(static sp =>
            new Mate.FileMateReceiptStore(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "sessions", "messages.json"), Mate.ReceiptRefusals.Sessions))
        .AddSingleton<IMateStartReport>(static sp => new MateFolder(sp.GetRequiredService<ISindriHome>()))
        .AddSingleton<IMateLimits>(sp =>
            new MateLimits(new MateFolder(sp.GetRequiredService<ISindriHome>()), sp.GetRequiredService<ICodexLimits>(),
                new ClaudeLimits(ClaudeLimits.Roots(environment, settings))))
        .AddSingleton<IMateLaunch>(static sp => new MateLaunchRegistry(sp.GetRequiredService<LauncherOptions>()))
        // issue 5966
        .AddSingleton<IMateRecordStore>(static sp =>
            new Mate.FileMateRecordStore(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, MateSession.FolderName)))
        .AddSingleton<IMateStarter>(static sp =>
            new MateStarter(new MateFolder(sp.GetRequiredService<ISindriHome>()), sp.GetRequiredService<IMateLaunch>(), sp.GetRequiredService<IAgentCatalog>(),
                sp.GetRequiredService<Core.Connections.IEnvironmentReader>(), sp.GetRequiredService<ISessionHost>(), sp.GetRequiredService<IMateRexHost>(),
                    new MateOwnerChoices(sp.GetRequiredService<IProfileSource>(),
                    sp.GetRequiredService<Core.Instructions.IStandingInstructions>())));

    private static LauncherOptions Options(Func<string, string?> environment, SindriSettings settings) => new(settings.Home)
    {
        SindriExecutable = SindriExecutable(environment),
        SindriHome = settings.Home,   // the sandbox needs a run directory under the resolved home even without an override
    };

    private static LauncherParts Parts(IServiceProvider sp, Func<AgentId, string?> builtinHash)
    {
        var catalog = sp.GetRequiredService<ReloadingAgentCatalog>();
        var tmux = sp.GetRequiredService<TmuxSessionHost>();
        var none = sp.GetRequiredService<NoSessionHost>();
        var t3 = sp.GetRequiredService<T3SessionHost>();
        ISessionHost HostFor(bool attended) => !attended ? tmux : catalog.Current.Host?.Kind switch
        {
            "none" => none,
            "t3" => t3,
            _ => tmux,
        };

        return new LauncherParts(catalog, HostFor, sp.GetRequiredService<ITerminalViewer>(), sp.GetRequiredService<LauncherOptions>(),
            sp.GetRequiredService<TimeProvider>())
        {
            OtherHosts = [t3],
            Processes = sp.GetService<IProcessTable>(),
            BuiltinHash = builtinHash,
            Approved = Approved(sp),
            ReviewCredentialVariables = ReviewCredentials(sp),
            McpFor = McpTargetFor(sp),
            Config = () => catalog.Current,
            Models = sp.GetRequiredService<IModelCatalog>(),
            Trust = sp.GetRequiredService<IAgentTrust>(),
            Worktrees = sp.GetRequiredService<Core.Worktrees.ILaunchWorktrees>(),
            Prepare = sp.GetService<IWorkspacePrepare>(),   // null when nothing registers the host-side prepare: a Step starts with whatever its worktree holds
            // null only in a test host; the product always registers a sandbox step (bubblewrap, Seatbelt or the refusing one)
            Sandbox = sp.GetService<ISandboxExecPort>(),
            SandboxModeFor = SandboxModeFor(sp),
            MemoryWait = new MemoryHold(FreeMemory.Read, LeastFreeMemory(sp), sp.GetRequiredService<TimeProvider>()).Ask,
            IsLive = LaunchIsLive(sp),
            EndLive = LaunchEndLive(sp),
            Interrupting = sp.GetRequiredService<LaunchLiveness>().Interrupting,
            Usage = name => sp.GetRequiredService<IReadOnlyDictionary<string, IUsageReader>>().GetValueOrDefault(name),
        };
    }

    /// <summary>Whether a launch's 'launches' view row is live (the sweep's test); a view that can't be read counts as live: nothing is replaced on a guess.</summary>
    private static Func<LaunchId, CancellationToken, ValueTask<bool>> LaunchIsLive(IServiceProvider sp) => async (launch, cancellationToken) =>
    {
        var scope = sp.CreateAsyncScope();
        try
        {
            var row = await scope.ServiceProvider.GetRequiredService<ILaunchViews>().Get(launch, cancellationToken).ConfigureAwait(false);
            return row.IsError || row.Value is { Live: true };
        }
        finally
        {
            await scope.DisposeAsync().ConfigureAwait(false);
        }
    };

    /// <summary>
    /// Where the T3 host keeps its map and how it reaches T3 Code: <c lang="text">T3CODE_HOME</c> (T3's own variable, default <c lang="text">~/.t3</c>) and
    /// <c lang="text">T3CODE_CLI_PATH</c> (which T3 sets for its own sessions), else T3's launcher in its home, else <c lang="text">t3</c> on the PATH.
    /// </summary>
    private static T3Options T3Options(IServiceProvider sp, Func<string, string?> environment)
    {
        var t3Home = LauncherStartup.NonEmpty(environment("T3CODE_HOME")) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".t3");
        var bundled = Path.Combine(t3Home, "bin", "t3");
        var cli = LauncherStartup.NonEmpty(environment("T3CODE_CLI_PATH")) ?? (File.Exists(bundled) ? bundled : "t3");
        return new T3Options(sp.GetRequiredService<LauncherOptions>().T3Directory, t3Home, cli);
    }

    /// <summary>The repo the approved profile names for a checkout path (the launcher passes the profile checkout as RepoPath; an engine step's worktree travels separately in LaunchRequest.Worktree, so only an exact checkout path matches) and the port Sindri answers on: the running instance's, else the profile's.</summary>
    private static Func<string, CancellationToken, ValueTask<McpTarget?>> McpTargetFor(IServiceProvider sp) => async (path, ct) =>
    {
        var latest = await sp.GetRequiredService<IApprovedProfile>().Latest(ct).ConfigureAwait(false);
        var repo = latest.IsError ? null : latest.Value?.Profile.Repos?.FirstOrDefault(r =>
            string.Equals(r.Path.TrimEnd('/'), path.TrimEnd('/'), StringComparison.Ordinal));
        if (repo is null)
        {
            return null;
        }

        var running = await sp.GetRequiredService<IEndpointFile>().Read(ct).ConfigureAwait(false);
        return new McpTarget(repo.Name, McpRegistration.Port(running.IsSuccess ? running.Value?.Url : null, latest.Value?.Profile.Api?.Port));
    };

    /// <summary>The launch's worktrees: git, or clove when the live profile's 'worktrees.strategy' says so (read per call, so an edit applies on save).</summary>
    private static LaunchWorktrees LaunchWorktreesFor(IServiceProvider sp, Func<string, string?> environment)
    {
        var git = sp.GetRequiredService<Core.Worktrees.IWorktrees>();
        return new LaunchWorktrees(git, new CloveWorktrees(git, trust: sp.GetService<IAgentTrust>()), async ct =>
        {
            var latest = await sp.GetRequiredService<IApprovedProfile>().Latest(ct).ConfigureAwait(false);
            return latest.IsError ? null : latest.Value?.Profile.Worktrees;
        }, environment);
    }

    private static Func<CancellationToken, ValueTask<AgentSettings?>> Approved(IServiceProvider sp) => async ct =>
    {
        var latest = await sp.GetRequiredService<IApprovedProfile>().Latest(ct).ConfigureAwait(false);
        return latest.IsError ? null : latest.Value?.Profile.Agents;
    };

    // Both profiles: an unapproved live 'review.credential: env:X' must not reach a Step either. A profile that can't be read is warned about and the other one still scrubs.
    internal static Func<CancellationToken, ValueTask<IReadOnlyList<string>>> ReviewCredentials(IServiceProvider sp) => async ct =>
    {
        var names = new List<string>();
        var approved = await sp.GetRequiredService<IApprovedProfile>().Latest(ct).ConfigureAwait(false);
        if (approved.IsError)
        {
            WarnUnreadable("approved", approved.Error.Message);
        }
        else if (CredentialName(approved.Value?.Profile) is { } fromApproved)
        {
            names.Add(fromApproved);
        }

        var live = await sp.GetRequiredService<IProfileSource>().Load(ct).ConfigureAwait(false);
        if (live.IsError)
        {
            WarnUnreadable("live", live.Error.Message);
        }
        else if (CredentialName(live.Value.Profile) is { } fromLive && !names.Contains(fromLive, StringComparer.Ordinal))
        {
            names.Add(fromLive);
        }

        return names;
    };

    // null for a 'command:' pointer or no block; the default variable is already in the fixed list.
    private static string? CredentialName(SindriProfile? profile) =>
        profile?.Review is { Credential: { } pointer } review && pointer.StartsWith("env:",
            StringComparison.Ordinal) ? PrReviewRules.CredentialVariable(review) : null;

    private static void WarnUnreadable(string which, string message) =>
        Console.Error.WriteLine("{\"level\":\"warn\",\"source\":\"sindri.launch\",\"message\":\"" + System.Text.Encodings.Web.JavaScriptEncoder.Default.Encode(
            $"the {which} profile can't be read, so its review.credential variable isn't scrubbed from the Step's environment: {message}") + "\"}");

    private static DetectionInputs Detection(IServiceProvider sp, Func<string, string?> environment) =>
        new(environment, ViewerProcess.OnLoginPath, async ct =>
            (await Create(sp, environment, new ViewerSection("warp")).Probe(ct).ConfigureAwait(false)).Present, TerminalTemplates.Load())
        {
            ResolveTarget = static (program, ct) => ViewerProcess.Output("bash", ["-lc", "readlink -f -- \"$(command -v -- \"$1\")\"", "_", program], ct),
        };

    private static ConfiguredViewer Viewer(IServiceProvider sp, Func<string, string?> environment) =>
        new(sp.GetRequiredService<ReloadingAgentCatalog>(), section => Create(sp, environment, section), Detection(sp, environment));

    /// <summary>The viewer adapter for a valid viewer section.</summary>
    /// <param name="host">The session host the window viewers attach through.</param>
    /// <param name="time">The clock of the viewers' observation window.</param>
    /// <param name="environment">The environment reader.</param>
    /// <param name="section">The viewer section, already checked by the reader.</param>
    /// <returns>The adapter; 'print' for a kind that opens no window here.</returns>
    internal static ITerminalViewer Create(ISessionHost host, TimeProvider time, Func<string, string?> environment, ViewerSection section) =>
        section.Kind switch
        {
            "warp" when !OperatingSystem.IsWindows() => new WarpViewer(WarpOptions(environment), host, time, Redactor.Default),
            "default-terminal" when !OperatingSystem.IsWindows() =>
                new DefaultTerminalViewer(new DefaultTerminalOptions { GetEnv = environment }, host, time, Redactor.Default),
            "exec-template" => new ExecTemplateViewer(
                new ExecTemplateOptions(section.Name!, section.Argv!), // why: a valid section has both
                host,
                time,
                Redactor.Default),
            "rex" => new PrintViewer(note: PrintViewer.RexNote),   // a stated choice (#4698): Rex is aw-meta-launch's viewer, Sindri has none and prints
            _ => new PrintViewer(),
        };

    private static ITerminalViewer Create(IServiceProvider sp, Func<string, string?> environment, ViewerSection section) =>
        Create(sp.GetRequiredService<TmuxSessionHost>(), sp.GetRequiredService<TimeProvider>(), environment, section);

    /// <summary>A restart inside the 60 s window must not leave a launch file in Warp's palette (UI spec 6.3): swept once when the launcher service starts, not on each viewer build.</summary>
    private static void WarpSweep(IServiceProvider sp, Func<string, string?> environment)
    {
        if (!OperatingSystem.IsWindows())
        {
            new WarpViewer(WarpOptions(environment), sp.GetRequiredService<TmuxSessionHost>(), sp.GetRequiredService<TimeProvider>(), Redactor.Default).Sweep();
        }
    }

    /// <summary>The program that runs <c lang="text">session wrap</c> inside the session: <c lang="text">AW_SINDRI_EXE</c>, else this process, else <c lang="text">sindri</c> on the PATH (under <c lang="text">dotnet run</c> the process is the dotnet host, which can't run the wrap).</summary>
    private static string SindriExecutable(Func<string, string?> environment)
    {
        if (LauncherStartup.NonEmpty(environment("AW_SINDRI_EXE")) is { } named)
        {
            return named;
        }

        var self = Environment.ProcessPath;
        return self is null || string.Equals(Path.GetFileNameWithoutExtension(self), "dotnet", StringComparison.OrdinalIgnoreCase) ? "sindri" : self;
    }

    // The owner's Codex sessions, then the separate agent home's.
    private static string[] CodexSessionRoots(Func<string, string?> environment, SindriSettings settings) =>
        [
            Path.Combine(LauncherStartup.NonEmpty(environment("CODEX_HOME")) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".codex"),
                "sessions"),
            $"{AgentHomes.For(settings.Home, AgentId.From("codex"))}/sessions",
        ];

    /// <summary>The usage readers over the CLIs' own transcript directories: where the CLIs write by default, or where their own variables point, and the separate agent homes a separate-login launch writes to.</summary>
    private static Dictionary<string, IUsageReader> UsageReaders(Func<string, string?> environment, SindriSettings settings)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var claudeProjects = ClaudeLimits.Roots(environment, settings);
        IUsageReader[] readers = [new ClaudeCodeUsage(claudeProjects[0], [claudeProjects[1]], new UsageReadCache(Path.Combine(settings.Home, "usage-cache"))),
            new CodexUsage(CodexSessionRoots(environment, settings)[0],
                [CodexSessionRoots(environment, settings)[1]], new UsageReadCache(Path.Combine(settings.Home, "usage-cache"))),
            new CursorUsage(Path.Combine(home, ".cursor", "projects"))];
        return readers.ToDictionary(static r => r.Name, StringComparer.Ordinal);
    }

    private static WarpViewerOptions WarpOptions(Func<string, string?> environment)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var mac = OperatingSystem.IsMacOS();
        var data = LauncherStartup.NonEmpty(environment("XDG_DATA_HOME")) ?? Path.Combine(home, ".local", "share");
        var dir = LauncherStartup.NonEmpty(environment("AW_WARP_LAUNCH_DIR")) ?? (mac ? Path.Combine(home, ".warp",
            "launch_configurations") : Path.Combine(data, "warp-terminal", "launch_configurations"));
        return new WarpViewerOptions(dir) { IsMac = mac, Opener = mac ? "open" : "xdg-open", GetEnv = environment };
    }
}
