using System.Text.Json;
using Aw.Context.Core.Facade;
using Aw.Kernel.Telemetry;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Commands.Probe;
using Aw.Sindri.Host.Daemon;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// The verb table: 'serve' runs the control plane; every other verb runs as a client in a short-lived container. A verb
/// that runs in process gets the same Compose as the API, so the CLI and the API share one composition; a verb that only
/// calls the API gets ComposeClient, and the usage gets none (CliCompositions, #3727). The CLI classes itself first (API
/// spec §6): that sets its caller headers and whether it may start the control plane (§7).
/// </summary>
internal static partial class CommandTable
{
    /// <summary>Runs one verb as Program does.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="configure">Tests only: changes the registrations after Compose, to swap a port for its fake; Program passes nothing.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> Run(string[] args, Func<string, string?> environment, TimeProvider clock, Action<IServiceCollection>? configure = null)
    {
        if (await BeforeAnyContainer(args, environment, clock).ConfigureAwait(false) is { } early)
        {
            return early;
        }

        // 'wf validate --skills <dir>': the folder the in-process verbs read their blocks from
        var skills = SkillsFlag.Apply(args, environment, Directory.GetCurrentDirectory());
        if (skills.IsError)
        {
            await Console.Error.WriteLineAsync($"{skills.Error.Code} {skills.Error.Message}").ConfigureAwait(false);
            return 2;
        }

        (args, environment) = skills.Value;
        var services = Container(args, environment, clock);
        configure?.Invoke(services);   // tests only: a test replaces a port with its fake; Program passes nothing
        var provider = services.BuildServiceProvider();
        await using (provider.ConfigureAwait(false))
        {
            if (provider.GetRequiredService<TelemetryStart>().Started)
            {
                // started (the full container, or an unknown AW_LOG_LEVEL): resolved, so the container disposes it. A client verb that never needed it starts nothing (#3727)
                _ = provider.GetRequiredService<TelemetryRuntime>();
            }

            var scope = provider.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var session = AgentSession.Detect(environment, Interactive());
                using var interrupt = Interrupt.For(args);   // Ctrl-C ends the streaming verbs and the job-following ones; no other verb listens
                return await Guarded(interrupt, Console.Error, i => Dispatch(args, session, scope.ServiceProvider, environment, i)).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Runs the verb; a Ctrl-C that cancels a call in flight ends it with 'interrupted' and exit 130 instead of a stack trace. Any other cancellation is a bug and propagates.</summary>
    /// <param name="interrupt">The listener whose token the Ctrl-C cancels.</param>
    /// <param name="stderr">Where 'interrupted' goes.</param>
    /// <param name="dispatch">Runs the verb.</param>
    /// <returns>The verb's exit code, or 130.</returns>
    internal static async Task<int> Guarded(Interrupt interrupt, TextWriter stderr, Func<Interrupt, Task<int>> dispatch)
    {
        try
        {
            return await dispatch(interrupt).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (interrupt.Token.IsCancellationRequested)
        {
            await stderr.WriteLineAsync("interrupted").ConfigureAwait(false);
            return 130;
        }
    }

    /// <summary>How serve starts when this command came over ssh; null in an ordinary terminal.</summary>
    private static SshStart? FromSsh(Func<string, string?> environment) =>
        environment(SshStart.Variable) is { Length: > 0 } && Environment.ProcessPath is { } sindri
        ? new SshStart(ProcessDaemonTool.Over(Composition.StartChild), OperatingSystem.IsMacOS(), sindri, Composition.StateHome(environment), environment,
            Composition.OwnerFolder)
        : null;

    private static async Task<int> Dispatch(string[] args, AgentSession session, IServiceProvider services, Func<string, string?> environment,
        Interrupt interrupt)
    {
        var options = services.GetRequiredService<JsonSerializerOptions>();
        var probe = services.GetRequiredService<IControlPlaneProbe>();
        var output = new Output(Console.Out, Console.Error, options);
        var cap = CliTimeout.Read(environment);   // a malformed value refuses the calls, not the verbs that make none
        // the ping and this client share the container's one handler (#3727)
        using var client = new ControlPlaneClient(probe, options, Headers(args, session, services), cap.IsError ? null : cap.Value,
            handler: services.GetRequiredService<HttpMessageHandler>(), refusal: cap.IsError ? cap.Error : null);
        StartCommand Start(bool headless) =>
            new(probe, services.GetRequiredService<IControlPlaneLauncher>(), client, output, services.GetRequiredService<TimeProvider>(),
                UiOpener(headless, environment), FromSsh(environment));
        var start = Start(headless: true);   // 'sindri --headless', and the start a human 'profile approve' may need
        var verbs = new Verbs(client, probe, output, services);
        var ct = interrupt.Token;
        return args switch
        {
            [] => await Start(headless: false).Run(ct).ConfigureAwait(false),
            ["--headless"] => await start.Run(ct).ConfigureAwait(false),
            ["status", .. var rest] when Follow(rest) is { } json =>
                await new FollowVerbs(client, probe, output, services.GetRequiredService<TimeProvider>())
                    .Run(json, ct).ConfigureAwait(false),
            ["status", .. var rest] when Json(rest) is { } json => await verbs.Status(json, ct).ConfigureAwait(false),
            ["scrub" or "self-heal", ..] or ["gateway", "stdio", ..] or ["remote", "connect" or "list" or "disconnect", ..] =>
                await InProcess(args, services, output, session, ct).ConfigureAwait(false),
            ["stop"] or ["stop", "--agents"] or ["restart", ..] =>
                await StopOrRestart(args, verbs, (client, probe, output), (services, start), ct).ConfigureAwait(false),
            ["profile", ..] =>
                await Profile(args, verbs, a => new Verbs(client, probe, output, services, c => start.EnsureRunning(!a.NoStart, c)),
                    (output, Headers(args, session, services)), ct).ConfigureAwait(false),
            ["views", "rebuild", .. var rest] when NoStart(rest) is { } noStart =>
                await new Verbs(client, probe, output, services, c => start.EnsureRunning(!noStart, c))
                    .RebuildViews(ct).ConfigureAwait(false),
            ["handoff", .. var rest] => await new HandoffVerbs(client, output, start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),
            ["open", .. var rest] =>
                await new OpenCommand(client, output, start.EnsureRunning, services.GetRequiredService<TimeProvider>())
                    .Run(rest, ct).ConfigureAwait(false),
            _ => await DispatchVerb(args, (client, output, verbs), (services, start, environment), session, interrupt).ConfigureAwait(false),
        };
    }

    private static Task<int> DispatchVerb(
        string[] args,
        (ControlPlaneClient Client, Output Output, Verbs Verbs) cli,
        (IServiceProvider Services, StartCommand Start, Func<string, string?> Environment) host,
        AgentSession session,
        Interrupt interrupt)
    {
        var ct = interrupt.Token;
        return args switch
        {
            ["queue" or "items" or "item" or "project" or "projects" or "todos" or "todo" or "connection" or "connections", ..] =>
                ItemOrProject(args, (cli.Client, cli.Output, host.Services), host.Start, ct, interrupt.Again),
            ["memory" or "memories" or "resources" or "worktree" or "worktrees" or "toolkit" or "toolkits" or "workshop", ..] =>
                ItemOrProject(args, (cli.Client, cli.Output, host.Services), host.Start, ct, interrupt.Again),
            ["proposal" or "proposals" or "digest" or "remote" or "mate" or "instructions", ..] =>
                ItemOrProject(args, (cli.Client, cli.Output, host.Services), host.Start, ct, interrupt.Again),
            ["linear" or "board" or "gateway", ..] or ["session", "links" or "focus-rex" or "bind", ..] =>
                LinearOrBoard(args, cli.Client, cli.Output, host.Start, ct),
            ["request" or "requests" or "decisions" or "decide" or "needs-you", ..] =>
                new RequestVerbs(cli.Client, cli.Output, (launch, c) => host.Start.EnsureRunning(launch, c)).Run(args, ct),
            ["index", "connect", .. var rest] => new IndexConnectVerbs(host.Services, cli.Output, host.Environment).Run(["connect", .. rest], ct),
            ["services" or "jobs", ..] or ["index", "embed", ..] =>
                JobCommands.Run(args, (cli.Client, cli.Output), host.Start.EnsureRunning,
                    host.Services.GetRequiredService<TimeProvider>(), (ct, interrupt.Again)),
            ["agents" or "skill" or "skills" or "setup" or "code-index" or "index" or "library" or "transcripts" or "review", ..] =>
                ReadVerbs(args, (cli.Client, cli.Output), (host.Services, host.Start), session, (ct, interrupt.Again)),
            ["repo", ..] => Repo(args, cli.Client, cli.Output, host.Services, (ct, interrupt.Again)),
            ["ledger", .. var rest] => new LedgerVerbs(cli.Client, cli.Output, (launch, c) => host.Start.EnsureRunning(launch, c)).Run(rest, ct),
            ["launch" or "session", ..] => LaunchOrSession(args, cli.Client, (cli.Output, host.Environment), host.Services, (ct, interrupt.Again)),
            _ => DispatchTail(args, cli, host, interrupt),
        };
    }

    private static async Task<int> DispatchTail(
        string[] args,
        (ControlPlaneClient Client, Output Output, Verbs Verbs) cli,
        (IServiceProvider Services, StartCommand Start, Func<string, string?> Environment) host,
        Interrupt interrupt)
    {
        var ct = interrupt.Token;
        return args switch
        {
            ["doctor", ..] =>
                await Doctor(args, cli.Verbs, new ProbeCommands(host.Services.GetRequiredService<IProcessAncestry>(),
                    host.Services.GetRequiredService<IHarnessVersions>(), host.Environment, Interactive()), cli.Output, ct).ConfigureAwait(false),
            ["onyx", "down", "--purge"] =>
                await OnyxPurgeCommand.Create(host.Services, cli.Output, new KeyboardPrompt(Console.In, Console.Error, Interactive()))
                    .Run(ct).ConfigureAwait(false),
            ["sandbox", ..] => await Sandbox(args, cli.Client, cli.Output, host.Services, ct).ConfigureAwait(false),
            ["mcp", .. var rest] => await new McpVerbs(host.Services, cli.Output).Run(rest, ct).ConfigureAwait(false),
            ["context", ..] => await ContextOrPin(args, (cli.Client, cli.Output), (host.Services, host.Start), (ct, interrupt.Again)).ConfigureAwait(false),
            ["workflow" or "wf" or "takeover" or "handback" or "answer", ..] =>
                await Workflows(args, host.Services, cli.Output,
                    new WorkflowDesk(cli.Client, Console.In, c => host.Start.EnsureRunning(launch: true, c), host.Environment), ct).ConfigureAwait(false),
            _ => await UnknownVerb(args, cli.Output).ConfigureAwait(false),
        };
    }

    /// <summary>'sindri scrub', 'sindri self-heal draft' (Tier 2 of scripts/sindri-self-heal.sh) and 'sindri gateway stdio': in process, never starting serve.</summary>
    private static Task<int> InProcess(string[] args, IServiceProvider services, Output output, AgentSession session, CancellationToken ct) => args switch
    {
        ["scrub", .. var rest] => new ScrubCommand(services, output, Console.In).Run(rest, ct),
        ["self-heal", .. var rest] => new SelfHealCommand(services, output, Console.In).Run(rest, ct),
        ["gateway", "stdio", .. var rest] => new GatewayVerbs(services, Console.Error).Run(rest, ct),
        // never starts serve
        ["remote", "connect" or "list" or "disconnect", ..] => new RemoteTunnelCommand(services, output, session, Console.In).Run(args[1..], ct),
        _ => UnknownVerb(args, output),
    };

    /// <summary>'sindri stop [--agents]' and 'sindri restart [--wait] [--timeout D]'.</summary>
    private static Task<int> StopOrRestart(string[] args, Verbs verbs, (ControlPlaneClient Client, IControlPlaneProbe Probe, Output Output) cli,
        (IServiceProvider Services, StartCommand Start) host, CancellationToken ct) => args is ["stop", ..]
        ? verbs.Stop(args.Length > 1, ct)
        : new RestartCommand(cli.Client, cli.Probe, host.Services.GetRequiredService<IProcessProbe>(), host.Start, cli.Output,
            host.Services.GetRequiredService<TimeProvider>()).Run(args[1..], ct);

    /// <summary>'sindri workflow|wf|outbox|takeover|handback|answer …'.</summary>
    private static async Task<int> Workflows(string[] args, IServiceProvider services, Output output, WorkflowDesk desk, CancellationToken ct) => args switch
    {
        ["workflow", .. var rest] => await WorkflowCommandTable.Run(rest, services, output, desk, ct).ConfigureAwait(false),
        ["wf", "create", .. var rest] => await new WfWriteVerbs(desk, output, services.GetService<Core.Graph.IYamlToJson>()).Create(rest, ct)
            .ConfigureAwait(false),
        ["wf", "edit", .. var rest] => await new WfWriteVerbs(desk, output, services.GetService<Core.Graph.IYamlToJson>()).Edit(rest, ct).ConfigureAwait(false),
        ["wf", "activate", .. var rest] => await new WfWriteVerbs(desk, output).Activate(rest, ct).ConfigureAwait(false),
        ["wf", "pause", .. var rest] => await new WfWriteVerbs(desk, output).Pause(rest, ct).ConfigureAwait(false),
        ["wf", "delete", .. var rest] => await new WfWriteVerbs(desk, output).Delete(rest, ct).ConfigureAwait(false),
        // a stored workflow goes to the server; a file stays in process
        ["wf", "validate", .. var rest] when CliCompositions.ValidatesStoredWorkflow(rest) => await new WfWriteVerbs(desk, output).Validate(rest, ct)
            .ConfigureAwait(false),
        // in process: reads the graph file, never starts or contacts serve
        ["wf", "validate", .. var rest] => await WfValidateCommand.Run(rest, services, output, ct).ConfigureAwait(false),
        ["wf", "run", .. var rest] => await WfRunCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "test", .. var rest] => await WfTestCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "timer", .. var rest] => await WfTimerCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "cancel", .. var rest] => await WfRunCommand.Cancel(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "rerun", .. var rerunArgs] => await WfRerunCommand.Run(rerunArgs, desk, output, ct).ConfigureAwait(false),
        ["wf", "clear-notes", .. var rest] => await WfClearNotesCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "seen", .. var rest] => await WfSeenCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        // in process: writes the launch's marker file
        ["wf", "switch", .. var rest] => await WfSwitchCommand.Run(rest, services, output).ConfigureAwait(false),
        ["wf", "takeover", .. var rest] => await WfAgentNodeCommand.TakeOver(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "handback", .. var rest] => await WfAgentNodeCommand.HandBack(rest, desk, output, ct).ConfigureAwait(false),
        // the reads go to the routes and never start the control plane
        ["wf", "list", .. var rest] => await new WfReadVerbs(desk.Client, output).List(rest, ct).ConfigureAwait(false),
        ["wf", "blocks", .. var rest] => await new WfReadVerbs(desk.Client, output).Blocks(rest, ct).ConfigureAwait(false),
        ["wf", "docs", .. var rest] => await new WfReadVerbs(desk.Client, output).Docs(rest, ct).ConfigureAwait(false),
        ["wf", "show", .. var rest] => await new WfReadVerbs(desk.Client, output).Show(rest, ct).ConfigureAwait(false),
        ["wf", "runs", .. var rest] => await new WfReadVerbs(desk.Client, output).Runs(rest, ct).ConfigureAwait(false),
        ["wf", "run-show", .. var rest] => await new WfReadVerbs(desk.Client, output).RunShow(rest, ct).ConfigureAwait(false),
        ["wf", "wait", .. var rest] => await new WfWaitVerb(desk.Client, output).Run(rest, ct).ConfigureAwait(false),
        ["takeover" or "handback", ..] => await WorkflowCommandTable.RunShort(args, output, desk, ct).ConfigureAwait(false),
        ["triage", "reopen", .. var rest] => await TriageReopenCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["answer", .. var rest] => await WfAnswerCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        _ => await UnknownVerb(args, output).ConfigureAwait(false),
    };

    /// <summary>'launch init|show' (box-local) and 'session wrap' (runs the agent under a launch).</summary>
    private static async Task<int> LaunchOrSession(string[] args, ControlPlaneClient client, (Output Output, Func<string, string?> Environment) io,
        IServiceProvider services, (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args switch
        {
            ["session", "wrap", .. var rest] => await SessionWrapVerb.Run(rest, client, services, io.Environment, signals.Interrupt).ConfigureAwait(false),
            ["launch", "probe", .. var probe] =>
                await new LaunchProbeVerb(client, io.Output, new JobFollower(client, io.Output, services.GetRequiredService<TimeProvider>())).Run(probe,
                    signals.Interrupt, signals.Again)
                .ConfigureAwait(false),
            ["launch", "picks", .. var picks] => await new LaunchPicksVerb(client, io.Output).Run(picks, signals.Interrupt).ConfigureAwait(false),
            ["launch", .. var rest] => await new LaunchVerbs(services.GetRequiredService<ILaunchSetup>(), io.Output).Run(rest, signals.Interrupt)
                .ConfigureAwait(false),
            _ => await UnknownVerb(args, io.Output).ConfigureAwait(false),
        };

    /// <summary>'sindri doctor [--dev] [--json]' and 'sindri doctor --probe [--harness NAME] [--json]'.</summary>
    private static async Task<int> Doctor(string[] args, Verbs verbs, ProbeCommands harnesses, Output output, CancellationToken ct) =>
        args switch
        {
            ["doctor", "--probe"] or ["doctor", "--probe", "--json"] => await output.Json(await harnesses.Probe(harness: null, ct).ConfigureAwait(false), 0)
                .ConfigureAwait(false),
            ["doctor", "--probe", "--harness", var name, .. var rest] when Json(rest) is not null =>
                await output.Json(await harnesses.Probe(name, ct).ConfigureAwait(false), 0)
                .ConfigureAwait(false),
            ["doctor", .. var rest] when WithoutDev(rest) is var plain && Json(plain.Args) is { } json =>
                await verbs.Doctor(json, ct, token => harnesses.DoctorChecks(plain.Dev, token)).ConfigureAwait(false),
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };

    /// <summary>'sindri repo add|status …': the repo add job and the repo status read.</summary>
    private static async Task<int> Repo(string[] args, ControlPlaneClient client, Output output, IServiceProvider services,
        (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args switch
        {
            ["repo", "add" or "onboard", ..] =>
                await new RepoVerbs(client, output, new JobFollower(client, output, services.GetRequiredService<TimeProvider>())).Run(args[1..],
                    signals.Interrupt, signals.Again)
                .ConfigureAwait(false),
            ["repo", "status", .. var rest] => await new RepoStatusVerb(services, output).Run(rest, signals.Interrupt).ConfigureAwait(false),
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };

    /// <summary>'sindri context pin …' and 'sindri context page set|remove' start a job a human may have to launch the control plane for; every other context verb is <see cref="Context"/>.</summary>
    private static async Task<int> ContextOrPin(string[] args, (ControlPlaneClient Client, Output Output) io,
        (IServiceProvider Services, StartCommand Start) host, (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args is ["context", "pin", ..]
            ? await new ContextPinVerbs(io.Client, io.Output, new JobFollower(io.Client, io.Output, host.Services.GetRequiredService<TimeProvider>()),
                host.Services, host.Start.EnsureRunning).Run(args[1..], signals.Interrupt, signals.Again)
                .ConfigureAwait(false)
            : args is ["context", "page", "set" or "remove", ..]
                ? await new ContextPageWriteVerbs(io.Client, io.Output, new JobFollower(io.Client, io.Output, host.Services.GetRequiredService<TimeProvider>()),
                    host.Services, host.Start.EnsureRunning).Run(args[1..], signals.Interrupt, signals.Again)
                    .ConfigureAwait(false)
                : await Context(args, io.Client, io.Output, host.Services, signals).ConfigureAwait(false);

    /// <summary>'sindri context …': one arm per verb family; the first that matches wins.</summary>
    private static Task<int> Context(string[] args, ControlPlaneClient client, Output output, IServiceProvider services,
        (CancellationToken Interrupt, CancellationToken Again) signals)
    {
        var ct = signals.Interrupt;
        ContextJobVerbs Jobs() => new(client, output, new JobFollower(client, output, services.GetRequiredService<TimeProvider>()));
        return args switch
        {
            ["context", "sources", "sync", .. var rest] => Jobs().Run(["sources", "sync", .. rest], ct, signals.Again),
            ["context", "map", "build", .. var rest] => Jobs().Run(["map", "build", .. rest], ct, signals.Again),
            ["context", "map", "refresh", .. var rest] => Jobs().Run(["map", "refresh", .. rest], ct, signals.Again),
            ["context", "show" or "neighbors" or "path", ..] => new ContextGraphVerbs(client, output).Run(args[1..], ct),
            ["context", "eval", "backtest", .. var rest] => Jobs().Run(["eval", "backtest", .. rest], ct, signals.Again),
            ["context", "eval", .. var rest] =>
                new ContextEvalVerbs(client, output, services.GetRequiredService<IContextEngine>()).Run(rest, ct),
            ["context", "filemap", "accept" or "reject", var link] =>
                new ContextMapVerbs(client, output, Interactive(), Console.In).Run(["review", args[2], link], ct),
            ["context", "page", .. var rest] => new ContextPageVerbs(client, output).Run(rest, ct),
            ["context", "search", .. var rest] => new ContextSearchVerb(client, output).Run(rest, ct),
            ["context", "subgraph", .. var rest] => new ContextSubgraphVerbs(client, output, Console.In).Run(rest, ct),
            ["context", "code", ..] => new ContextCodeVerbs(client, output).Run(args[2..], ct),
            ["context", "lenses" or "history" or "filemap", ..] => new ContextLensVerbs(client, output).Run(args[1..], ct),
            ["context", "map", "whole", .. var rest] => new ContextWholeVerb(client, output).Run(rest, ct),
            ["context", "map", .. var rest] => new ContextMapVerbs(client, output, Interactive(), Console.In).Run(rest, ct),
            ["context", .. var rest] => new ContextVerbs(client, output).Run(rest, ct),
            _ => UnknownVerb(args, output),
        };
    }

    /// <summary>
    /// The caller headers. The token store is Infrastructure's (registered with it); a missing token file means a human
    /// call carries no token and the API refuses it (SND-AUTH-001). The repo is looked up at the first call, from the
    /// working directory.
    /// </summary>
    /// <param name="args">The command line (the repo lookup follows the verb: #3727).</param>
    /// <param name="session">How the CLI classes itself.</param>
    /// <param name="services">The container.</param>
    /// <returns>The headers.</returns>
    internal static CallerHeaders Headers(string[] args, AgentSession session, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(args);
        return CallerHeaders.For(session, services.GetRequiredService<IHumanTokenStore>(),
            ct =>
                CallerHeaders.RepoOf(services.GetRequiredService<IApprovedProfile>(), services.GetRequiredService<IRepoLocator>(), Environment.CurrentDirectory,
                    ct),
            withRepo: !ReadsWithoutRepo(args));
    }

    // #3727: the verbs that send no X-Sindri-Repo, and so never read the profile or run git to find it. An allowlist, each entry checked against the server: the workflow reads (GET /sindri/workflows, /sindri/workflows/{slug},
    // /sindri/workflows/{slug}/runs, /sindri/workflow-runs/{run} and its wait, blocks, docs) reach slices that never read the caller's repo. Every other verb, a session caller's included, looks it up as before.
    private static bool ReadsWithoutRepo(string[] args) => args is ["wf", "list" or "show" or "runs" or "run-show" or "wait" or "blocks" or "docs", ..];

    /// <summary>What bare 'sindri' does to open the app; 'sindri --headless' opens nothing.</summary>
    internal static Func<string>? UiOpener(bool headless, Func<string, string?> environment) =>
        headless ? null : () => UiLauncher.Open(UiLauncher.Locate(environment, AppContext.BaseDirectory));

    private static bool Interactive() => !Console.IsInputRedirected && !Console.IsOutputRedirected;

    private static async Task<int> UnknownVerb(string[] args, Output output)
    {
        _ = await output.Error(SindriErrors.UnknownVerb.With($"'{string.Join(' ', args)}' is not a sindri command")).ConfigureAwait(false);
        await Console.Error.WriteLineAsync(Usage.Text).ConfigureAwait(false);
        return 2;
    }
}
