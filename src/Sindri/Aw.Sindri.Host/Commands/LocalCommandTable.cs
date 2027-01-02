using System.Text.Json;
using Aw.Context.Core.Facade;
using Aw.Kernel.Telemetry;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Commands.Probe;
using Aw.Sindri.Host.Registration;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// What 'sindri-server' runs. 'serve' is the control plane, a bare start and '--headless' start it detached, and '--local &lt;verb&gt;' runs one verb that needs the server's own code in this
/// process: 'sindri' hands those over (Aw.Sindri.Cli's CliRoutes names them). Every local verb gets the same Compose as the API, so the two share one composition.
/// </summary>
internal static class LocalCommandTable
{
    /// <summary>The flag 'sindri' puts before a verb it hands over.</summary>
    internal const string LocalFlag = "--local";

    /// <summary>Runs one command line as Program does.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="configure">Tests only: changes the registrations after Compose, to swap a port for its fake; Program passes nothing.</param>
    /// <returns>The exit code.</returns>
    internal static Task<int> Run(
        string[] args, Func<string, string?> environment, TimeProvider clock, Action<IServiceCollection>? configure = null) => args switch
        {
            // why first: a local verb must still see AW_SINDRI_LAUNCH and AW_SINDRI_ONEOFF, which Daemon takes out ('remote connect' refuses a session by them, SND-AUTH-002)
            [LocalFlag, .. var local] => Local(local, environment, clock, configure),
            [] or ["--headless"] or ["serve", ..] => Daemon(args, environment, clock),
            _ => UnknownVerb(args, new Output(Console.Out, Console.Error, SindriJson.CreateOptions())),
        };

    /// <summary>'serve' (the control plane builds its own container), 'serve install-daemon', and the detached start of a bare 'sindri' and 'sindri --headless'.</summary>
    private static async Task<int> Daemon(string[] args, Func<string, string?> environment, TimeProvider clock)
    {
        ServeCommand.DropSessionMarks();   // before anything is started: every child inherits this process's environment
        switch (args)
        {
            case ["serve"]:
                var lastResort = new Server.ShutdownDeadline(TimeSpan.FromSeconds(60), Composition.EndProcess, Console.Error);
                // In the foreground; the lease keeps a second one out.
                return await ServeCommand.Run(environment, clock, Console.Error, lastResort: lastResort).ConfigureAwait(false);
            case ["serve", "install-daemon", .. var daemon]:
                return await ServeDaemonVerb.Run(daemon, environment, ServeDaemonVerb.Real(), (Console.Out, Console.Error), CancellationToken.None)
                    .ConfigureAwait(false);
            case [] or ["--headless"]:
                return await Start(headless: args.Length > 0, environment, clock).ConfigureAwait(false);
            default:
                return await UnknownVerb(args, new Output(Console.Out, Console.Error, SindriJson.CreateOptions())).ConfigureAwait(false);
        }
    }

    // The start needs no store, so it builds only the client's adapters.
    private static async Task<int> Start(bool headless, Func<string, string?> environment, TimeProvider clock)
    {
        var provider = new ServiceCollection().AddSingleton(clock).AddSingleton(SindriJson.CreateOptions())
            .AddClientAdapters(environment).BuildServiceProvider();
        await using (provider.ConfigureAwait(false))
        {
            var output = new Output(Console.Out, Console.Error, provider.GetRequiredService<JsonSerializerOptions>());
            using var client = Client(AgentSession.Detect(environment, Interactive()), provider, environment);
            return await Starter(provider, client, output, environment, UiOpener(headless, environment))
                .Run(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static StartCommand Starter(
        IServiceProvider services, ControlPlaneClient client, Output output, Func<string, string?> environment, Func<string>? openUi = null) =>
        new(services.GetRequiredService<IControlPlaneProbe>(), services.GetRequiredService<IControlPlaneLauncher>(),
            client, output, services.GetRequiredService<TimeProvider>(), openUi, FromSsh(environment));

    private static ControlPlaneClient Client(AgentSession session, IServiceProvider services, Func<string, string?> environment)
    {
        var cap = CliTimeout.Read(environment);   // a malformed value refuses the calls, not the verbs that make none
        return new ControlPlaneClient(
            services.GetRequiredService<IControlPlaneProbe>(), services.GetRequiredService<JsonSerializerOptions>(), Headers(session, services),
            cap.IsError ? null : cap.Value, handler: services.GetRequiredService<HttpMessageHandler>(), refusal: cap.IsError ? cap.Error : null);
    }

    private static async Task<int> Local(string[] args, Func<string, string?> environment, TimeProvider clock, Action<IServiceCollection>? configure)
    {
        if (await BeforeAnyContainer(args, environment).ConfigureAwait(false) is { } early)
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
        var services = Composition.Compose(new ServiceCollection(), environment, clock);
        configure?.Invoke(services);
        var provider = services.BuildServiceProvider();
        await using (provider.ConfigureAwait(false))
        {
            _ = provider.GetRequiredService<TelemetryRuntime>();   // resolved, so the container disposes it
            var scope = provider.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var session = AgentSession.Detect(environment, Interactive());
                using var interrupt = Interrupt.For(args);   // Ctrl-C ends the streaming verbs and the job-following ones; no other verb listens
                return await interrupt.Guard(Console.Error, i => Dispatch(args, session, scope.ServiceProvider, environment, i)).ConfigureAwait(false);
            }
        }
    }

    /// <summary>'sandbox explain|show' (they read only the plan file, never the state directory, the ledger or telemetry: sandbox spec 3.6) and the help of 'mcp register'; null for every other verb.</summary>
    private static async Task<int?> BeforeAnyContainer(string[] args, Func<string, string?> environment)
    {
        switch (args)
        {
            case ["sandbox", "explain", .. var explain]:
                return await SandboxExplainVerb.Run(explain, environment, Console.Out, Console.Error, CancellationToken.None).ConfigureAwait(false);
            case ["sandbox", "show", .. var show]:
                return await SandboxShowVerb.Run(show, environment, Console.Out, Console.Error, CancellationToken.None).ConfigureAwait(false);
            case ["mcp", "register", "--help" or "-h"]:
                await Console.Out.WriteAsync(McpVerbs.Help).ConfigureAwait(false);
                return 0;
            default:
                return null;
        }
    }

    /// <summary>How serve starts when this command came over ssh; null in an ordinary terminal.</summary>
    private static SshStart? FromSsh(Func<string, string?> environment) =>
        environment(SshStart.Variable) is { Length: > 0 } && Environment.ProcessPath is { } sindri
        ? new SshStart(ProcessDaemonTool.Over(Composition.StartChild), OperatingSystem.IsMacOS(), sindri, Composition.StateHome(environment), environment,
            Composition.OwnerFolder)
        : null;

    private static async Task<int> Dispatch(
        string[] args, AgentSession session, IServiceProvider services, Func<string, string?> environment, Interrupt interrupt)
    {
        var ct = interrupt.Token;
        var output = new Output(Console.Out, Console.Error, services.GetRequiredService<JsonSerializerOptions>());
        using var client = Client(session, services, environment);
        return args switch
        {
            ["profile" or "doctor", ..] => await ProfileOrDoctor(args, services, output, environment, ct).ConfigureAwait(false),
            ["context", ..] => await Context(
                args, (client, output), (services, Starter(services, client, output, environment)),
                (ct, interrupt.Again)).ConfigureAwait(false),
            ["session", "wrap", .. var rest] => await SessionWrapVerb.Run(rest, client, services, environment, ct).ConfigureAwait(false),
            ["setup", .. var rest] => await new SetupOfflineVerb(output,
                services.GetRequiredService<Kernel.Services.IService<Features.GetSetup.GetSetupOfflineRequest, Features.GetSetup.GetSetupResponse>>())
                .Run(rest, ct).ConfigureAwait(false),
            _ => await InProcess(args, services, output, (session, environment), ct).ConfigureAwait(false),
        };
    }

    /// <summary>The verbs that never start or contact serve.</summary>
    private static Task<int> InProcess(
        string[] args, IServiceProvider services, Output output, (AgentSession Session, Func<string, string?> Environment) caller,
        CancellationToken ct) => args switch
        {
            ["self-heal", .. var rest] => // 'self-heal draft': Tier 2 of scripts/sindri-self-heal.sh.
                new SelfHealCommand(services, output, Console.In).Run(rest, ct),
            ["remote", "connect" or "list" or "disconnect", ..] => new RemoteTunnelCommand(services, output, caller.Session, Console.In).Run(args[1..], ct),
            ["index", "connect", ..] => new IndexConnectVerbs(services, output, caller.Environment).Run(args[1..], ct),
            ["index", "duplicates", .. var rest] => DuplicatesCommand.Run(rest, services, output, ct),   // reads the code index file and git (issue 4928)
            ["library", "validate", .. var rest] => new LibraryValidate(output).Run(rest, ct),
            ["repo", "status", .. var rest] => new RepoStatusVerb(services, output).Run(rest, ct),
            ["launch", .. var rest] => new LaunchVerbs(services.GetRequiredService<ILaunchSetup>(), output).Run(rest, ct),
            ["mcp", .. var rest] => new McpVerbs(services, output).Run(rest, ct),
            ["onyx", "down", "--purge"] => OnyxPurgeCommand.Create(services, output, new KeyboardPrompt(Console.In, Console.Error, Interactive())).Run(ct),
            ["review", "readiness", .. var rest] =>
                ReviewReadinessCommand.Run(rest, services, output, ct),   // reads the forge and the local records (issue 5222)
            ["sandbox", "exec", .. var rest] => new SandboxExecVerb(output, services).Run(rest, ct),
            ["sandbox", "login", .. var rest] => new SandboxLoginVerb(output, services).Run(rest, ct),
            ["todo", "note", "set" or "stop", ..] => new TodoNoteVerbs(services, output).Run(args, ct),
            ["transcripts", .. var rest] =>
                // Fenced unless a person is on a terminal.
                TranscriptsCommand.Run(rest, services, output, fence: TranscriptsCommand.Fenced(caller.Session), ct),
            ["wf", "validate", .. var rest] => WfValidateCommand.Run(rest, services, output, ct),
            _ => UnknownVerb(args, output),
        };

    private static Task<int> ProfileOrDoctor(string[] args, IServiceProvider services, Output output, Func<string, string?> environment, CancellationToken ct)
    {
        var verbs = new LocalVerbs(output, services);
        return args switch
        {
            ["profile", "validate", .. var rest] when Json(rest) is { } json => verbs.Validate(json, ct),
            ["profile", "init", .. var rest] when Json(rest) is { } json => verbs.InitProfile(json, ct),
            ["profile", "set", .. var rest] when SetArguments(rest) is { } set => verbs.SetProfileKey(set.Key, set.Value, set.Json, ct),
            ["doctor", ..] => Doctor(
                args, verbs, new ProbeCommands(
                services.GetRequiredService<IProcessAncestry>(), services.GetRequiredService<IHarnessVersions>(), environment,
                Interactive()), output, ct),
            _ => UnknownVerb(args, output),
        };
    }

    /// <summary>'sindri doctor [--dev] [--json]' and 'sindri doctor --probe [--harness NAME] [--json]'.</summary>
    private static async Task<int> Doctor(string[] args, LocalVerbs verbs, ProbeCommands harnesses, Output output, CancellationToken ct) =>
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

    /// <summary>'context pin …' and 'context page set|remove' start a job, which a person may have to start the control plane for; 'context eval' asks the engine in process.</summary>
    private static Task<int> Context(string[] args, (ControlPlaneClient Client, Output Output) io, (IServiceProvider Services, StartCommand Start) host,
        (CancellationToken Interrupt, CancellationToken Again) signals)
    {
        JobFollower Follower() => new(io.Client, io.Output, host.Services.GetRequiredService<TimeProvider>());
        return args switch
        {
            ["context", "pin", ..] => new ContextPinVerbs(io.Client, io.Output, Follower(), host.Services, host.Start.EnsureRunning)
                .Run(args[1..], signals.Interrupt, signals.Again),
            ["context", "page", "set" or "remove", ..] =>
                new ContextPageWriteVerbs(io.Client, io.Output, Follower(), host.Services, host.Start.EnsureRunning)
                    .Run(args[1..], signals.Interrupt, signals.Again),
            ["context", "eval", .. var rest] => new ContextEvalVerbs(io.Client, io.Output, host.Services.GetRequiredService<IContextEngine>())
                .Run(rest, signals.Interrupt),
            _ => UnknownVerb(args, io.Output),
        };
    }

    /// <summary>
    /// The caller headers. The token store is Infrastructure's (registered with it); a missing token file means a human
    /// call carries no token and the API refuses it (SND-AUTH-001). The repo is looked up at the first call, from the
    /// working directory.
    /// </summary>
    /// <param name="session">How the CLI classes itself.</param>
    /// <param name="services">The container.</param>
    /// <returns>The headers.</returns>
    internal static CallerHeaders Headers(AgentSession session, IServiceProvider services)
    {
        return CallerHeaders.For(session, services.GetRequiredService<IHumanTokenStore>(),
            ct =>
                CallerHeaders.RepoOf(services.GetRequiredService<IApprovedProfile>(), services.GetRequiredService<IRepoLocator>(), Environment.CurrentDirectory,
                    ct));
    }

    /// <summary>What bare 'sindri' does to open the app; 'sindri --headless' opens nothing.</summary>
    internal static Func<string>? UiOpener(bool headless, Func<string, string?> environment) =>
        headless ? null : () => UiLauncher.Open(UiLauncher.Locate(environment, AppContext.BaseDirectory));

    /// <summary>'profile set &lt;key&gt; &lt;value&gt; [--json]', the flag first or last; the key and value are the two words that aren't it.</summary>
    private static (string Key, string Value, bool Json)? SetArguments(string[] rest) => rest switch
    {
        [var key, var value] when key != "--json" && value != "--json" => (key, value, false),
        ["--json", var key, var value] when key != "--json" && value != "--json" => (key, value, true),
        [var key, var value, "--json"] when key != "--json" && value != "--json" => (key, value, true),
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

    private static bool Interactive() => !Console.IsInputRedirected && !Console.IsOutputRedirected;

    private static Task<int> UnknownVerb(string[] args, Output output) =>
        output.Error(SindriErrors.UnknownVerb.With($"'{string.Join(' ', args)}' is not a sindri command (fix: sindri help)"));
}
