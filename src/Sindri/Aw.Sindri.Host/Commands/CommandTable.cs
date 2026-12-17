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

        var skills = SkillsFlag.Apply(args, environment, Directory.GetCurrentDirectory());   // 'recipe validate|eval --skills <dir>' and 'wf validate --skills <dir>': the folder the in-process verbs read their blocks from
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
                _ = provider.GetRequiredService<TelemetryRuntime>();   // started (the full container, or an unknown AW_LOG_LEVEL): resolved, so the container disposes it. A client verb that never needed it starts nothing (#3727)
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

    private static async Task<int> Dispatch(string[] args, AgentSession session, IServiceProvider services, Func<string, string?> environment, Interrupt interrupt)
    {
        var options = services.GetRequiredService<JsonSerializerOptions>();
        var probe = services.GetRequiredService<IControlPlaneProbe>();
        var output = new Output(Console.Out, Console.Error, options);
        var cap = CliTimeout.Read(environment);   // a malformed value refuses the calls, not the verbs that make none
        using var client = new ControlPlaneClient(probe, options, Headers(args, session, services), cap.IsError ? null : cap.Value, handler: services.GetRequiredService<HttpMessageHandler>(), refusal: cap.IsError ? cap.Error : null);   // the ping and this client share the container's one handler (#3727)
        StartCommand Start(bool headless) => new(probe, services.GetRequiredService<IControlPlaneLauncher>(), client, output, services.GetRequiredService<TimeProvider>(), UiOpener(headless, environment));
        var start = Start(headless: true);   // 'sindri --headless', and the start a human 'profile approve' may need
        var verbs = new Verbs(client, probe, output, services);
        var ct = interrupt.Token;
        return args switch
        {
            [] or ["--headless"] => await Start(headless: args is ["--headless"]).Run(ct).ConfigureAwait(false),   // bare 'sindri' also opens the app
            ["status", .. var rest] when Follow(rest) is { } json => await new FollowVerbs(client, probe, output, services.GetRequiredService<TimeProvider>()).Run(json, ct).ConfigureAwait(false),
            ["status", .. var rest] when Json(rest) is { } json => await verbs.Status(json, ct).ConfigureAwait(false),
            ["scrub", .. var rest] => await new ScrubCommand(services, output, Console.In).Run(rest, ct).ConfigureAwait(false),
            ["self-heal", .. var rest] => await new SelfHealCommand(services, output, Console.In).Run(rest, ct).ConfigureAwait(false),   // Tier 2 of scripts/sindri-self-heal.sh: in process, never starts serve
            ["stop"] or ["restart", ..] => await StopOrRestart(args, verbs, (client, probe, output), (services, start), ct).ConfigureAwait(false),
            ["profile", ..] => await Profile(args, verbs, a => new Verbs(client, probe, output, services, c => start.EnsureRunning(!a.NoStart, c)), (output, Headers(args, session, services)), ct).ConfigureAwait(false),
            ["views", "rebuild", .. var rest] when NoStart(rest) is { } noStart => await new Verbs(client, probe, output, services, c => start.EnsureRunning(!noStart, c)).RebuildViews(ct).ConfigureAwait(false),
            ["handoff", .. var rest] => await new HandoffVerbs(client, output, start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),
            ["open", .. var rest] => await new OpenCommand(client, output, start.EnsureRunning, services.GetRequiredService<TimeProvider>()).Run(rest, ct).ConfigureAwait(false),
            ["queue" or "items" or "item" or "project" or "projects" or "todos" or "todo" or "connection" or "connections" or "memory" or "memories" or "resources" or "worktree" or "worktrees" or "toolkit" or "toolkits" or "proposal" or "proposals", ..] => await ItemOrProject(args, (client, output, services), start, ct, interrupt.Again).ConfigureAwait(false),
            ["linear" or "board", ..] or ["session", "links", ..] => await LinearOrBoard(args, client, output, start, ct).ConfigureAwait(false),
            ["request" or "requests" or "decisions" or "decide" or "needs-you", ..] => await new RequestVerbs(client, output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct).ConfigureAwait(false),
            ["index", "connect", .. var rest] => await new IndexConnectVerbs(services, output, environment).Run(["connect", .. rest], ct).ConfigureAwait(false),
            ["services" or "jobs", ..] or ["index", "embed", ..] => await JobCommands.Run(args, (client, output), start.EnsureRunning, services.GetRequiredService<TimeProvider>(), (ct, interrupt.Again)).ConfigureAwait(false),
            ["review", "receipt", .. var rest] => await new ReviewReceiptVerbs(client, output, start.EnsureRunning, environment).Run(rest, ct).ConfigureAwait(false),   // a launched reviewer's receipt, proven with AW_SINDRI_LAUNCH_SECRET (issue 5222)
            ["agents" or "skill" or "skills" or "setup" or "code-index" or "index" or "library" or "transcripts" or "review", ..] => await ReadVerbs(args, (client, output), (services, start), session, (ct, interrupt.Again)).ConfigureAwait(false),
            ["repo", ..] => await Repo(args, client, output, services, (ct, interrupt.Again)).ConfigureAwait(false),
            ["ledger", .. var rest] => await new LedgerVerbs(client, output, (launch, c) => start.EnsureRunning(launch, c)).Run(rest, ct).ConfigureAwait(false),
            ["launch" or "session", ..] => await LaunchOrSession(args, client, (output, environment), services, (ct, interrupt.Again)).ConfigureAwait(false),
            ["doctor", ..] => await Doctor(args, verbs, new ProbeCommands(services.GetRequiredService<IProcessAncestry>(), services.GetRequiredService<IHarnessVersions>(), environment, Interactive()), output, ct).ConfigureAwait(false),
            ["onyx", "down", "--purge"] => await OnyxPurgeCommand.Create(services, output, new PurgePrompt(Console.In, Console.Error, Interactive())).Run(ct).ConfigureAwait(false),
            ["sandbox", ..] => await Sandbox(args, client, output, services, ct).ConfigureAwait(false),
            ["mcp", .. var rest] => await new McpVerbs(services, output).Run(rest, ct).ConfigureAwait(false),
            ["context", ..] => await ContextOrPin(args, (client, output), (services, start), (ct, interrupt.Again)).ConfigureAwait(false),
            ["workflow" or "wf" or "takeover" or "handback" or "answer", ..] => await Workflows(args, services, output, new RecipeDesk(client, Console.In, c => start.EnsureRunning(launch: true, c), environment), ct).ConfigureAwait(false),
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };
    }

    /// <summary>'sindri linear show|comment|edit' and 'sindri board list|show|create'.</summary>
    private static async Task<int> LinearOrBoard(string[] args, ControlPlaneClient client, Output output, StartCommand start, CancellationToken ct) => args switch
    {
        ["linear", "show" or "comment" or "reply" or "edit", ..] => await new LinearVerbs(client, output, start.EnsureRunning).Run(args[1..], ct).ConfigureAwait(false),
        ["session", "links", ..] => await new BoardVerbs(client, output, start.EnsureRunning).Run(args[1..], ct).ConfigureAwait(false),
        ["board", "list" or "show" or "create", ..] => await new BoardVerbs(client, output, start.EnsureRunning).Run(args[1..], ct).ConfigureAwait(false),
        _ => await UnknownVerb(args, output).ConfigureAwait(false),
    };

    /// <summary>'sindri stop' and 'sindri restart [--wait] [--timeout D]'.</summary>
    private static Task<int> StopOrRestart(string[] args, Verbs verbs, (ControlPlaneClient Client, IControlPlaneProbe Probe, Output Output) cli, (IServiceProvider Services, StartCommand Start) host, CancellationToken ct) => args is ["stop"]
        ? verbs.Stop(ct)
        : new RestartCommand(cli.Client, cli.Probe, host.Services.GetRequiredService<IProcessProbe>(), host.Start, cli.Output, host.Services.GetRequiredService<TimeProvider>()).Run(args[1..], ct);

    /// <summary>'sindri workflow|wf|outbox|takeover|handback|answer …'.</summary>
    private static async Task<int> Workflows(string[] args, IServiceProvider services, Output output, RecipeDesk desk, CancellationToken ct) => args switch
    {
        ["workflow", .. var rest] => await WorkflowCommandTable.Run(rest, services, output, desk, ct).ConfigureAwait(false),
        ["wf", "create", .. var rest] => await new WfWriteVerbs(desk, output).Create(rest, ct).ConfigureAwait(false),
        ["wf", "edit", .. var rest] => await new WfWriteVerbs(desk, output).Edit(rest, ct).ConfigureAwait(false),
        ["wf", "activate", .. var rest] => await new WfWriteVerbs(desk, output).Activate(rest, ct).ConfigureAwait(false),
        ["wf", "pause", .. var rest] => await new WfWriteVerbs(desk, output).Pause(rest, ct).ConfigureAwait(false),
        ["wf", "delete", .. var rest] => await new WfWriteVerbs(desk, output).Delete(rest, ct).ConfigureAwait(false),
        ["wf", "validate", .. var rest] when CliCompositions.ValidatesStoredWorkflow(rest) => await new WfWriteVerbs(desk, output).Validate(rest, ct).ConfigureAwait(false),   // a stored workflow goes to the server; a file stays in process
        ["wf", "validate", .. var rest] => await WfValidateCommand.Run(rest, services, output, ct).ConfigureAwait(false),   // in process: reads the graph file, never starts or contacts serve
        ["wf", "run", .. var rest] => await WfRunCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "test", .. var rest] => await WfTestCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "cancel", .. var rest] => await WfRunCommand.Cancel(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "rerun", .. var rerunArgs] => await WfRerunCommand.Run(rerunArgs, desk, output, ct).ConfigureAwait(false),
        ["wf", "seen", .. var rest] => await WfSeenCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "takeover", .. var rest] => await WfAgentNodeCommand.TakeOver(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "handback", .. var rest] => await WfAgentNodeCommand.HandBack(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "list", .. var rest] => await new WfReadVerbs(desk.Client, output).List(rest, ct).ConfigureAwait(false),   // the reads go to the routes and never start the control plane
        ["wf", "blocks", .. var rest] => await new WfReadVerbs(desk.Client, output).Blocks(rest, ct).ConfigureAwait(false),
        ["wf", "docs", .. var rest] => await new WfReadVerbs(desk.Client, output).Docs(rest, ct).ConfigureAwait(false),
        ["wf", "show", .. var rest] => await new WfReadVerbs(desk.Client, output).Show(rest, ct).ConfigureAwait(false),
        ["wf", "runs", .. var rest] => await new WfReadVerbs(desk.Client, output).Runs(rest, ct).ConfigureAwait(false),
        ["wf", "run-show", .. var rest] => await new WfReadVerbs(desk.Client, output).RunShow(rest, ct).ConfigureAwait(false),
        ["takeover" or "handback", ..] => await WorkflowCommandTable.RunShort(args, services, output, desk, ct).ConfigureAwait(false),
        ["answer", .. var rest] => await WfAnswerCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        _ => await UnknownVerb(args, output).ConfigureAwait(false),
    };

    /// <summary>'launch init|show' (box-local) and 'session wrap' (runs the agent under a launch).</summary>
    private static async Task<int> LaunchOrSession(string[] args, ControlPlaneClient client, (Output Output, Func<string, string?> Environment) io, IServiceProvider services, (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args switch
        {
            ["session", "wrap", .. var rest] => await SessionWrapVerb.Run(rest, client, services, io.Environment, signals.Interrupt).ConfigureAwait(false),
            ["launch", "probe", .. var probe] => await new LaunchProbeVerb(client, io.Output, new JobFollower(client, io.Output, services.GetRequiredService<TimeProvider>())).Run(probe, signals.Interrupt, signals.Again).ConfigureAwait(false),
            ["launch", "picks", .. var picks] => await new LaunchPicksVerb(client, io.Output).Run(picks, signals.Interrupt).ConfigureAwait(false),
            ["launch", .. var rest] => await new LaunchVerbs(services.GetRequiredService<ILaunchSetup>(), io.Output).Run(rest, signals.Interrupt).ConfigureAwait(false),
            _ => await UnknownVerb(args, io.Output).ConfigureAwait(false),
        };

    /// <summary>'sindri doctor [--dev] [--json]' and 'sindri doctor --probe [--harness NAME] [--json]'.</summary>
    private static async Task<int> Doctor(string[] args, Verbs verbs, ProbeCommands harnesses, Output output, CancellationToken ct) =>
        args switch
        {
            ["doctor", "--probe"] or ["doctor", "--probe", "--json"] => await output.Json(await harnesses.Probe(harness: null, ct).ConfigureAwait(false), 0).ConfigureAwait(false),
            ["doctor", "--probe", "--harness", var name, .. var rest] when Json(rest) is not null => await output.Json(await harnesses.Probe(name, ct).ConfigureAwait(false), 0).ConfigureAwait(false),
            ["doctor", .. var rest] when WithoutDev(rest) is var plain && Json(plain.Args) is { } json =>
                await verbs.Doctor(json, ct, token => harnesses.DoctorChecks(plain.Dev, token)).ConfigureAwait(false),
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };

    /// <summary>'sindri repo add|status …': the repo add job and the repo status read.</summary>
    private static async Task<int> Repo(string[] args, ControlPlaneClient client, Output output, IServiceProvider services, (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args switch
        {
            ["repo", "add" or "onboard", ..] => await new RepoVerbs(client, output, new JobFollower(client, output, services.GetRequiredService<TimeProvider>())).Run(args[1..], signals.Interrupt, signals.Again).ConfigureAwait(false),
            ["repo", "status", .. var rest] => await new RepoStatusVerb(services, output).Run(rest, signals.Interrupt).ConfigureAwait(false),
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };

    /// <summary>'sindri context pin …' and 'sindri context page set|remove' start a job a human may have to launch the control plane for; every other context verb is <see cref="Context"/>.</summary>
    private static async Task<int> ContextOrPin(string[] args, (ControlPlaneClient Client, Output Output) io, (IServiceProvider Services, StartCommand Start) host, (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args is ["context", "pin", ..]
            ? await new ContextPinVerbs(io.Client, io.Output, new JobFollower(io.Client, io.Output, host.Services.GetRequiredService<TimeProvider>()), host.Services, host.Start.EnsureRunning).Run(args[1..], signals.Interrupt, signals.Again).ConfigureAwait(false)
            : args is ["context", "page", "set" or "remove", ..]
                ? await new ContextPageWriteVerbs(io.Client, io.Output, new JobFollower(io.Client, io.Output, host.Services.GetRequiredService<TimeProvider>()), host.Services, host.Start.EnsureRunning).Run(args[1..], signals.Interrupt, signals.Again).ConfigureAwait(false)
                : await Context(args, io.Client, io.Output, host.Services, signals).ConfigureAwait(false);

    /// <summary>'sindri context …': one arm per verb family; the first that matches wins.</summary>
    private static async Task<int> Context(string[] args, ControlPlaneClient client, Output output, IServiceProvider services, (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args switch
        {
            ["context", "sources", "sync", .. var rest] => await new ContextJobVerbs(client, output, new JobFollower(client, output, services.GetRequiredService<TimeProvider>())).Run(["sources", "sync", .. rest], signals.Interrupt, signals.Again).ConfigureAwait(false),
            ["context", "map", "build", .. var rest] => await new ContextJobVerbs(client, output, new JobFollower(client, output, services.GetRequiredService<TimeProvider>())).Run(["map", "build", .. rest], signals.Interrupt, signals.Again).ConfigureAwait(false),
            ["context", "map", "refresh", .. var rest] => await new ContextJobVerbs(client, output, new JobFollower(client, output, services.GetRequiredService<TimeProvider>())).Run(["map", "refresh", .. rest], signals.Interrupt, signals.Again).ConfigureAwait(false),
            ["context", "show" or "neighbors" or "path", ..] => await new ContextGraphVerbs(client, output).Run(args[1..], signals.Interrupt).ConfigureAwait(false),
            ["context", "eval", "backtest", .. var rest] => await new ContextJobVerbs(client, output, new JobFollower(client, output, services.GetRequiredService<TimeProvider>())).Run(["eval", "backtest", .. rest], signals.Interrupt, signals.Again).ConfigureAwait(false),
            ["context", "eval", .. var rest] => await new ContextEvalVerbs(client, output, services.GetRequiredService<IContextEngine>()).Run(rest, signals.Interrupt).ConfigureAwait(false),
            ["context", "filemap", "accept" or "reject", var link] => await new ContextMapVerbs(client, output, Interactive(), Console.In).Run(["review", args[2], link], signals.Interrupt).ConfigureAwait(false),
            ["context", "page", .. var rest] => await new ContextPageVerbs(client, output).Run(rest, signals.Interrupt).ConfigureAwait(false),
            ["context", "search", .. var rest] => await new ContextSearchVerb(client, output).Run(rest, signals.Interrupt).ConfigureAwait(false),
            ["context", "subgraph", .. var rest] => await new ContextSubgraphVerbs(client, output, Console.In).Run(rest, signals.Interrupt).ConfigureAwait(false),
            ["context", "code", ..] => await new ContextCodeVerbs(client, output).Run(args[2..], signals.Interrupt).ConfigureAwait(false),
            ["context", "lenses" or "history" or "filemap", ..] => await new ContextLensVerbs(client, output).Run(args[1..], signals.Interrupt).ConfigureAwait(false),
            ["context", "map", "whole", .. var rest] => await new ContextWholeVerb(client, output).Run(rest, signals.Interrupt).ConfigureAwait(false),
            ["context", "map", .. var rest] => await new ContextMapVerbs(client, output, Interactive(), Console.In).Run(rest, signals.Interrupt).ConfigureAwait(false),
            ["context", .. var rest] => await new ContextVerbs(client, output).Run(rest, signals.Interrupt).ConfigureAwait(false),
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };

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
            ct => CallerHeaders.RepoOf(services.GetRequiredService<IApprovedProfile>(), services.GetRequiredService<IRepoLocator>(), Environment.CurrentDirectory, ct),
            withRepo: !ReadsWithoutRepo(args));
    }

    // #3727: the verbs that send no X-Sindri-Repo, and so never read the profile or run git to find it. An allowlist, each entry checked against the server: the workflow reads (GET /sindri/workflows, /sindri/workflows/{slug},
    // /sindri/workflows/{slug}/runs, /sindri/workflow-runs/{run}, blocks, docs) reach slices that never read the caller's repo. Every other verb, a session caller's included, looks it up as before.
    private static bool ReadsWithoutRepo(string[] args) => args is ["wf", "list" or "show" or "runs" or "run-show" or "blocks" or "docs", ..];

    /// <summary>What bare 'sindri' does to open the app; 'sindri --headless' opens nothing.</summary>
    internal static Func<string>? UiOpener(bool headless, Func<string, string?> environment) =>
        headless ? null : () => UiLauncher.Open(UiLauncher.Locate(environment, AppContext.BaseDirectory));

    /// <summary>'status --follow [--json]': whether it asks for JSON, or null when it isn't a follow.</summary>
    private static bool? Follow(string[] rest) => rest switch
    {
        ["--follow"] => false,
        ["--follow", "--json"] or ["--json", "--follow"] => true,
        _ => null,
    };

    /// <summary>'sindri doctor' arguments without '--dev', and whether it was there.</summary>
    private static (bool Dev, string[] Args) WithoutDev(string[] rest) =>
        rest.Contains("--dev", StringComparer.Ordinal) ? (true, [.. rest.Where(a => !string.Equals(a, "--dev", StringComparison.Ordinal))]) : (false, rest);

    private static bool? Json(string[] rest) => rest switch
    {
        [] => false,
        ["--json"] => true,
        _ => null,
    };

    /// <summary>'views rebuild [--no-start]'.</summary>
    private static bool? NoStart(string[] rest) => rest switch
    {
        [] => false,
        ["--no-start"] => true,
        _ => null,
    };

    /// <summary>'profile approve [--no-start] [&lt;hash&gt;]', the flag on either side of the hash.</summary>
    private static (string? Hash, bool NoStart)? Approval(string[] rest) => rest switch
    {
        [] => (null, false),
        ["--no-start"] => (null, true),
        ["--no-start", var hash] => (hash, true),
        [var hash, "--no-start"] => (hash, true),
        [var hash] when !hash.StartsWith("--", StringComparison.Ordinal) => (hash, false),
        _ => null,
    };

    private static bool Interactive() => !Console.IsInputRedirected && !Console.IsOutputRedirected;

    private static async Task<int> UnknownVerb(string[] args, Output output)
    {
        _ = await output.Error(SindriErrors.UnknownVerb.With($"'{string.Join(' ', args)}' is not a sindri command")).ConfigureAwait(false);
        await Console.Error.WriteLineAsync(Usage.Text).ConfigureAwait(false);
        return 2;
    }
}
