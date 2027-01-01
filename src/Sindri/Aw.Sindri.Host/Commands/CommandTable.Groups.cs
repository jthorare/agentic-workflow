namespace Aw.Sindri.Host.Commands;

/// <summary>The verb groups Dispatch hands a whole family to.</summary>
internal static partial class CommandTable
{
    /// <summary>'sindri profile validate|init|set|approve …'.</summary>
    private static async Task<int> Profile(string[] args, Verbs verbs, Func<(string? Hash, bool NoStart), Verbs> approving, (Output Output, CallerHeaders Caller) caller, CancellationToken ct) => args switch
    {
        ["profile", "validate", .. var rest] when Json(rest) is { } json => await verbs.Validate(json, ct).ConfigureAwait(false),
        ["profile", "init", .. var rest] when Json(rest) is { } json => await verbs.InitProfile(json, ct).ConfigureAwait(false),
        ["profile", "set", .. var rest] when SetArguments(rest) is { } set => await verbs.SetProfileKey(set.Key, set.Value, set.Json, ct).ConfigureAwait(false),
        ["profile", "approve", .. var rest] when Approval(rest) is { } a => await approving(a).Approve(a.Hash, ct).ConfigureAwait(false),
        _ => await UnknownVerb(args, caller.Output).ConfigureAwait(false),
    };

    /// <summary>'profile set &lt;key&gt; &lt;value&gt; [--json]', the flag first or last; the key and value are the two words that aren't it.</summary>
    private static (string Key, string Value, bool Json)? SetArguments(string[] rest) => rest switch
    {
        [var key, var value] when key != "--json" && value != "--json" => (key, value, false),
        ["--json", var key, var value] when key != "--json" && value != "--json" => (key, value, true),
        [var key, var value, "--json"] when key != "--json" && value != "--json" => (key, value, true),
        _ => null,
    };

    /// <summary>'sindri agents|skill|skills|setup|code-index|index|library|transcripts|review …': the verbs that only call the control plane (the reads never start it; 'index sync', 'library sync' and 'setup --apply' may).</summary>
    private static async Task<int> ReadVerbs(string[] args, (ControlPlaneClient Client, Output Output) api, (IServiceProvider Services, StartCommand Start) host, AgentSession session, (CancellationToken Interrupt, CancellationToken Again) signals)
    {
        var (client, output) = api;
        var ct = signals.Interrupt;
        return args switch
        {
            ["agents", .. var rest] => await new AgentsVerbs(client, output).Run(rest, ct).ConfigureAwait(false),
            ["skills", .. var rest] => await new SkillsVerbs(client, output).Run(rest, ct).ConfigureAwait(false),
            ["setup", .. var rest] when CliCompositions.AppliesSetup(rest) =>
                await new SetupApplyVerb(client, output, host.Start.EnsureRunning, host.Services.GetRequiredService<TimeProvider>()).Run(rest, ct).ConfigureAwait(false),   // may start serve (first-run spec decision 10)
            ["setup", .. var rest] => await new SetupVerbs(client, output, host.Services.GetRequiredService<Kernel.Services.IService<Features.GetSetup.GetSetupOfflineRequest, Features.GetSetup.GetSetupResponse>>()).Run(rest, ct).ConfigureAwait(false),
            ["code-index", .. var rest] => await new CodeIndexVerbs(client, output).Run(rest, ct).ConfigureAwait(false),
            ["index", "duplicates", .. var rest] => await DuplicatesCommand.Run(rest, host.Services, output, ct).ConfigureAwait(false),   // in process: reads the code index file and git, never starts or contacts serve (issue 4928)
            ["index", .. var rest] => await Index(client, output, host).Run(rest, ct, signals.Again).ConfigureAwait(false),
            ["library", .. var rest] => await new LibraryVerbs(Index(client, output, host), client, output).Run(rest, ct, signals.Again).ConfigureAwait(false),
            ["review", "receipt", .. var rest] => await new ReviewReceiptVerbs(client, output, host.Start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),   // a Sindri-launched reviewer's receipt (issue 5222): never starts serve
            ["artifact", .. var rest] => await new ArtifactVerbs(client, output, host.Start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),   // 'artifact attach': the owner's proofs to a PR; never starts serve
            ["review", "readiness", .. var rest] => await ReviewReadinessCommand.Run(rest, host.Services, output, ct).ConfigureAwait(false),   // in process: reads the forge and the local records, never starts or contacts serve (issue 5222)
            ["transcripts", .. var rest] => await TranscriptsCommand.Run(rest, host.Services, output, fence: TranscriptsCommand.Fenced(session), ct).ConfigureAwait(false),   // in process: reads the transcript files, never starts or contacts serve; fenced unless a person is on a terminal
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };
    }

    private static IndexVerbs Index(ControlPlaneClient client, Output output, (IServiceProvider Services, StartCommand Start) host) =>
        new(client, output, new JobFollower(client, output, host.Services.GetRequiredService<TimeProvider>()), Interactive(), Console.In, host.Start.EnsureRunning);

    /// <summary>'sindri queue|items|item|project|todo|connection|memory|resources|toolkit|proposal|digest|instructions …': the item and project families.</summary>
    private static Task<int> ItemOrProject(string[] args, (ControlPlaneClient Client, Output Output, IServiceProvider Services) host, StartCommand start, CancellationToken ct, CancellationToken again) => args switch
    {
        ["todo", "note", "set" or "stop", ..] => new TodoNoteVerbs(host.Services, host.Output).Run(args, ct),
        ["todos" or "todo", ..] => new TodoVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c), noteKey: c => TodoNoteTargets.Read(host.Services, c)).Run(args, ct),
        ["project" or "projects", ..] => new ProjectVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct),
        ["connection" or "connections", ..] => new ConnectionVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct),
        ["worktree" or "worktrees", ..] => new WorktreeVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct),
        ["resources", ..] => new ResourceVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct),
        ["toolkit" or "toolkits", ..] => new ToolkitVerbs(host.Client, host.Output, new JobFollower(host.Client, host.Output, host.Services.GetRequiredService<TimeProvider>()), (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct, again),
        ["workshop", ..] => new WorkshopVerbs(host.Client, host.Output, Directory.GetCurrentDirectory(), new KeyboardPrompt(Console.In, Console.Error, KeyboardPrompt.AtTerminal(Console.IsInputRedirected, Console.IsOutputRedirected, Console.IsErrorRedirected)), TimeProvider.System, start.EnsureRunning).Run(args, ct),
        ["mate", .. var mate] => new MateVerbs(host.Client, host.Output, start.EnsureRunning).Run(mate, ct),
        ["instructions", .. var said] => new InstructionsVerbs(host.Client, host.Output, Console.In, (launch, c) => start.EnsureRunning(launch, c)).Run(said, ct),
        ["digest", ..] => new DigestVerb(host.Client, host.Output, c => start.EnsureRunning(launch: false, c)).Run(args, ct),
        ["remote", ..] => new RemoteVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct),
        ["proposal" or "proposals", ..] => new ProposalVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct),
        ["memory" or "memories", ..] => new MemoryVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct),
        _ => new ItemVerbs(host.Client, host.Output, (launch, c) => start.EnsureRunning(launch, c)).Run(args, ct),
    };

    /// <summary>'sindri linear show|comment|reply|edit', 'sindri linear project create|edit|update', 'sindri board list|show|create|card|wall', 'sindri session links', 'sindri session focus-rex' and 'sindri session bind'.</summary>
    private static async Task<int> LinearOrBoard(string[] args, ControlPlaneClient client, Output output, StartCommand start, CancellationToken ct) => args switch
    {
        ["linear", "show" or "comment" or "reply" or "edit", ..] => await new LinearVerbs(client, output, start.EnsureRunning).Run(args[1..], ct).ConfigureAwait(false),
        ["linear", "project", .. var rest] => await new LinearProjectVerbs(client, output, start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),
        ["session", "links", ..] => await new BoardVerbs(client, output, start.EnsureRunning).Run(args[1..], ct).ConfigureAwait(false),
        ["session", "bind", .. var rest] => await new BindAgentVerbs(client, output, start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),
        ["session", "focus-rex", .. var rest] => await new RexFocusVerbs(client, output, start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),
        ["gateway", .. var rest] => await new GatewayTokenVerbs(client, output, start.EnsureRunning).Run(rest, ct).ConfigureAwait(false),
        ["board", "list" or "show" or "create" or "archive" or "delete" or "settings" or "sync" or "card" or "wall" or "numbers" or "binding", ..] =>
            await new BoardVerbs(client, output, start.EnsureRunning).Run(args[1..], ct).ConfigureAwait(false),
        _ => await UnknownVerb(args, output).ConfigureAwait(false),
    };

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
}
