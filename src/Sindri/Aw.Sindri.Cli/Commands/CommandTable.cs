using Aw.Scrub;
using Aw.Sindri.Cli.Delegation;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Cli.Commands;

/// <summary>
/// The verb table of 'sindri'. <see cref="CliRoutes"/> says where a command line runs; the ones that run here are dispatched below. The CLI classes itself first (API spec §6): that sets its
/// caller headers and whether it may start the control plane (§7).
/// </summary>
internal static partial class CommandTable
{
    /// <summary>Runs one verb as Program does.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="configure">Tests only: replaces a service with its fake; Program passes nothing.</param>
    /// <param name="server">Tests only: takes a handed-over command line in place of 'sindri-server'; Program passes nothing.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> Run(string[] args, Func<string, string?> environment, TimeProvider clock, Func<CliServices, CliServices>? configure = null,
        ServerExec? server = null)
    {
        server ??= new ServerExec(Environment.ProcessPath, environment, ProcessReplace.With);
        switch (CliRoutes.Of(args))
        {
            case CliRoute.Help:
                await Console.Out.WriteAsync(Usage.Text + "\n").ConfigureAwait(false);
                return 0;
            case CliRoute.Daemon or CliRoute.Server:
                return await HandOver(server, args, CliRoutes.Of(args)).ConfigureAwait(false);
            case CliRoute.Here:
            default:
                return args is ["scrub", .. var scrub]
                    ? await Scrub(scrub).ConfigureAwait(false)
                    : await Here(args, environment, clock, server, configure).ConfigureAwait(false);
        }
    }

    // It comes back only when the server can't run.
    private static async Task<int> HandOver(ServerExec server, string[] args, CliRoute route)
    {
        var refused = server.Run(args, route);
        await Console.Error.WriteLineAsync($"{refused.Code} {refused.Message}").ConfigureAwait(false);
        return 2;
    }

    // why apart: the pre-commit hook runs it on every commit, so it builds nothing but the scan
    private static Task<int> Scrub(string[] args) =>
        new ScrubCommand(new ScrubEngine(Git).Service, new Output(Console.Out, Console.Error, CliJson.CreateOptions()), Console.In)
            .Run(args, CancellationToken.None);

    private static async Task<ScrubGitRun> Git(string repository, string[] arguments, CancellationToken cancellationToken)
    {
        var run = await GitProcess.Run(repository, arguments, cancellationToken).ConfigureAwait(false);
        return new ScrubGitRun(run.Exit, run.Output, run.Error);
    }

    private static async Task<int> Here(
        string[] args, Func<string, string?> environment, TimeProvider clock, ServerExec server, Func<CliServices, CliServices>? configure)
    {
        using var real = CliServices.Create(environment, clock, server);
        var services = configure?.Invoke(real) ?? real;
        var session = AgentSession.Detect(environment, Interactive());
        using var interrupt = Interrupt.For(args);   // Ctrl-C ends the streaming verbs and the job-following ones; no other verb listens
        return await interrupt.Guard(Console.Error, i => Dispatch(args, session, services, environment, i)).ConfigureAwait(false);
    }

    /// <summary>How serve starts when this command came over ssh; null in an ordinary terminal.</summary>
    private static SshStart? FromSsh(Func<string, string?> environment, string home) =>
        environment(SshStart.Variable) is { Length: > 0 } && ServerBinary.Find(Environment.ProcessPath) is { } server
        ? new SshStart(ProcessDaemonTool.Over(StartChild), OperatingSystem.IsMacOS(), server, home, environment,
            OwnerOnly.EnsureDirectory)
        : null;

    private static System.Diagnostics.ProcessStartInfo StartChild(string fileName, IEnumerable<string>? arguments = null) =>
        ChildEnvironment.Start(fileName, arguments);

    private static async Task<int> Dispatch(string[] args, AgentSession session, CliServices services, Func<string, string?> environment,
        Interrupt interrupt)
    {
        var options = services.Json;
        var probe = services.Probe;
        var output = new Output(Console.Out, Console.Error, options);
        var cap = CliTimeout.Read(environment);   // a malformed value refuses the calls, not the verbs that make none
        // the ping and this client share the services' one handler (#3727)
        using var client = new ControlPlaneClient(probe, options, Headers(args, session, services), cap.IsError ? null : cap.Value,
            handler: services.Handler, refusal: cap.IsError ? cap.Error : null);
        // The start a human's command may need.
        var start = new StartCommand(probe, services.Launcher, client, output, services.Clock, ssh: FromSsh(environment, services.Paths.Home));
        var verbs = new Verbs(client, probe, output);
        var ct = interrupt.Token;
        return args switch
        {
            ["status", .. var rest] when Follow(rest) is { } json =>
                await new FollowVerbs(client, probe, output, services.Clock)
                    .Run(json, ct).ConfigureAwait(false),
            ["status", .. var rest] when VerbArguments.Json(rest) is { } json => await verbs.Status(json, ct).ConfigureAwait(false),
            ["gateway", "stdio", .. var rest] => await new GatewayVerbs(services, Console.Error).Run(rest, ct).ConfigureAwait(false),   // never starts serve
            ["stop"] or ["stop", "--agents"] or ["restart", ..] =>
                await StopOrRestart(args, verbs, (client, probe, output), (services, start), ct).ConfigureAwait(false),
            ["profile", ..] =>
                await Profile(args, a => new Verbs(client, probe, output, c => start.EnsureRunning(!a.NoStart, c)),
                    (output, Headers(args, session, services)), ct).ConfigureAwait(false),
            ["views", "rebuild", .. var rest] when NoStart(rest) is { } noStart =>
                await new Verbs(client, probe, output, c => start.EnsureRunning(!noStart, c))
                    .RebuildViews(ct).ConfigureAwait(false),
            ["handoff", .. var rest] => await new HandoffVerbs(client, output, start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),
            ["open", .. var rest] =>
                await new OpenCommand(client, output, start.EnsureRunning, services.Clock)
                    .Run(rest, ct).ConfigureAwait(false),
            _ => await DispatchVerb(args, (client, output, verbs), (services, start, environment), interrupt).ConfigureAwait(false),
        };
    }

    private static Task<int> DispatchVerb(
        string[] args,
        (ControlPlaneClient Client, Output Output, Verbs Verbs) cli,
        (CliServices Services, StartCommand Start, Func<string, string?> Environment) host,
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
            ["services" or "jobs", ..] or ["index", "embed", ..] =>
                JobCommands.Run(args, (cli.Client, cli.Output), host.Start.EnsureRunning,
                    host.Services.Clock, (ct, interrupt.Again)),
            ["agents" or "skill" or "skills" or "setup" or "code-index" or "index" or "library" or "transcripts" or "review", ..] =>
                ReadVerbs(args, (cli.Client, cli.Output), (host.Services, host.Start), (ct, interrupt.Again)),
            ["repo", ..] => Repo(args, cli.Client, cli.Output, host.Services, (ct, interrupt.Again)),
            ["ledger", .. var rest] => new LedgerVerbs(cli.Client, cli.Output, (launch, c) => host.Start.EnsureRunning(launch, c)).Run(rest, ct),
            ["launch" or "session", ..] => LaunchOrSession(args, cli.Client, (cli.Output, host.Environment), host.Services, (ct, interrupt.Again)),
            _ => DispatchTail(args, cli, host, interrupt),
        };
    }

    private static async Task<int> DispatchTail(
        string[] args,
        (ControlPlaneClient Client, Output Output, Verbs Verbs) cli,
        (CliServices Services, StartCommand Start, Func<string, string?> Environment) host,
        Interrupt interrupt)
    {
        var ct = interrupt.Token;
        return args switch
        {
            ["sandbox", ..] => await Sandbox(args, cli.Client, cli.Output, host.Services, ct).ConfigureAwait(false),
            ["context", ..] => await Context(args, cli.Client, cli.Output, host.Services, (ct, interrupt.Again)).ConfigureAwait(false),
            ["workflow" or "wf" or "takeover" or "handback" or "answer", ..] =>
                await Workflows(args, host.Services, cli.Output,
                    new WorkflowDesk(cli.Client, Console.In, c => host.Start.EnsureRunning(launch: true, c), host.Environment), ct).ConfigureAwait(false),
            _ => await UnknownVerb(args, cli.Output).ConfigureAwait(false),
        };
    }

    /// <summary>'sindri stop [--agents]' and 'sindri restart [--wait] [--timeout D]'.</summary>
    private static Task<int> StopOrRestart(string[] args, Verbs verbs, (ControlPlaneClient Client, IControlPlaneProbe Probe, Output Output) cli,
        (CliServices Services, StartCommand Start) host, CancellationToken ct) => args is ["stop", ..]
        ? verbs.Stop(args.Length > 1, ct)
        : new RestartCommand(cli.Client, cli.Probe, host.Services.Running, host.Start, cli.Output,
            host.Services.Clock).Run(args[1..], ct);

    /// <summary>'sindri workflow|wf|outbox|takeover|handback|answer …'.</summary>
    private static async Task<int> Workflows(string[] args, CliServices services, Output output, WorkflowDesk desk, CancellationToken ct) => args switch
    {
        ["workflow", .. var rest] => await WorkflowCommandTable.Run(rest, services.Clock, output, desk, ct).ConfigureAwait(false),
        ["wf", "create", .. var rest] => await new WfWriteVerbs(desk, output, services.Yaml).Create(rest, ct)
            .ConfigureAwait(false),
        ["wf", "edit", .. var rest] => await new WfWriteVerbs(desk, output, services.Yaml).Edit(rest, ct).ConfigureAwait(false),
        ["wf", "activate", .. var rest] => await new WfWriteVerbs(desk, output).Activate(rest, ct).ConfigureAwait(false),
        ["wf", "pause", .. var rest] => await new WfWriteVerbs(desk, output).Pause(rest, ct).ConfigureAwait(false),
        ["wf", "delete", .. var rest] => await new WfWriteVerbs(desk, output).Delete(rest, ct).ConfigureAwait(false),
        // a stored workflow; CliRoutes hands a file to sindri-server
        ["wf", "validate", .. var rest] => await new WfWriteVerbs(desk, output).Validate(rest, ct)
            .ConfigureAwait(false),
        ["wf", "run", .. var rest] => await WfRunCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "test", .. var rest] => await WfTestCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "timer", .. var rest] => await WfTimerCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "cancel", .. var rest] => await WfRunCommand.Cancel(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "rerun", .. var rerunArgs] => await WfRerunCommand.Run(rerunArgs, desk, output, ct).ConfigureAwait(false),
        ["wf", "clear-notes", .. var rest] => await WfClearNotesCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        ["wf", "seen", .. var rest] => await WfSeenCommand.Run(rest, desk, output, ct).ConfigureAwait(false),
        // in process: writes the launch's marker file
        ["wf", "switch", .. var rest] => await WfSwitchCommand.Run(rest, services.Launches, output).ConfigureAwait(false),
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

    /// <summary>'launch probe|picks'.</summary>
    private static async Task<int> LaunchOrSession(string[] args, ControlPlaneClient client, (Output Output, Func<string, string?> Environment) io,
        CliServices services, (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args switch
        {
            ["launch", "probe", .. var probe] =>
                await new LaunchProbeVerb(client, io.Output, new JobFollower(client, io.Output, services.Clock)).Run(probe,
                    signals.Interrupt, signals.Again)
                .ConfigureAwait(false),
            ["launch", "picks", .. var picks] => await new LaunchPicksVerb(client, io.Output).Run(picks, signals.Interrupt).ConfigureAwait(false),
            _ => await UnknownVerb(args, io.Output).ConfigureAwait(false),
        };

    /// <summary>'sindri repo add|onboard …': the repo add job.</summary>
    private static async Task<int> Repo(string[] args, ControlPlaneClient client, Output output, CliServices services,
        (CancellationToken Interrupt, CancellationToken Again) signals) =>
        args switch
        {
            ["repo", "add" or "onboard", ..] =>
                await new RepoVerbs(client, output, new JobFollower(client, output, services.Clock)).Run(args[1..],
                    signals.Interrupt, signals.Again)
                .ConfigureAwait(false),
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };

    /// <summary>'sindri context …': one arm per verb family; the first that matches wins.</summary>
    private static Task<int> Context(string[] args, ControlPlaneClient client, Output output, CliServices services,
        (CancellationToken Interrupt, CancellationToken Again) signals)
    {
        var ct = signals.Interrupt;
        ContextJobVerbs Jobs() => new(client, output, new JobFollower(client, output, services.Clock));
        return args switch
        {
            ["context", "sources", "sync", .. var rest] => Jobs().Run(["sources", "sync", .. rest], ct, signals.Again),
            ["context", "map", "build", .. var rest] => Jobs().Run(["map", "build", .. rest], ct, signals.Again),
            ["context", "map", "refresh", .. var rest] => Jobs().Run(["map", "refresh", .. rest], ct, signals.Again),
            ["context", "show" or "neighbors" or "path", ..] => new ContextGraphVerbs(client, output).Run(args[1..], ct),
            ["context", "eval", "backtest", .. var rest] => Jobs().Run(["eval", "backtest", .. rest], ct, signals.Again),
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
    /// The caller headers. A missing token file means a human
    /// call carries no token and the API refuses it (SND-AUTH-001). The repo is looked up at the first call, from the
    /// working directory.
    /// </summary>
    /// <param name="args">The command line (the repo lookup follows the verb: #3727).</param>
    /// <param name="session">How the CLI classes itself.</param>
    /// <param name="services">The services.</param>
    /// <returns>The headers.</returns>
    internal static CallerHeaders Headers(string[] args, AgentSession session, CliServices services)
    {
        ArgumentNullException.ThrowIfNull(args);
        return CallerHeaders.For(session, services.Tokens,
            ct =>
                CallerHeaders.RepoOf(services.Profile, services.Repos, Environment.CurrentDirectory, ct),
            withRepo: CliRoutes.NamesRepo(args));
    }

    private static bool Interactive() => !Console.IsInputRedirected && !Console.IsOutputRedirected;

    private static async Task<int> UnknownVerb(string[] args, Output output)
    {
        _ = await output.Error(SindriErrors.UnknownVerb.With($"'{string.Join(' ', args)}' is not a sindri command")).ConfigureAwait(false);
        await Console.Error.WriteLineAsync(Usage.Text).ConfigureAwait(false);
        return 2;
    }
}
