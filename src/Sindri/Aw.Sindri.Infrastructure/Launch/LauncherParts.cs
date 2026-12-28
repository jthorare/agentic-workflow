using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What <see cref="Launcher"/> is composed of: the catalog, the host and viewer ports, and the facts SL8 and the config gate read.</summary>
/// <param name="Catalog">The agent catalog (a reloading one in the product: each launch reads the file as it is then).</param>
/// <param name="HostFor">The host for a launch: the tmux host for Steps (SL4), the configured one (tmux, none or t3) for human opens.</param>
/// <param name="Viewer">The terminal viewer (attended launches only).</param>
/// <param name="Options">Files and bounds.</param>
/// <param name="Time">The clock the stage bounds run on.</param>
internal sealed record LauncherParts(IAgentCatalog Catalog, Func<bool, ISessionHost> HostFor, ITerminalViewer Viewer, LauncherOptions Options, TimeProvider Time)
{
    /// <summary>Where a one-line warning goes (a skill trial's worktree that was kept); stderr by default.</summary>
    public Action<string> Warn { get; init; } = static line => Console.Error.WriteLine(line);

    /// <summary>The built-in entry's argvHash for an id (a bin-only override keeps it, SL8), or null for an id with no built-in.</summary>
    public Func<AgentId, string?> BuiltinHash { get; init; } = static _ => null;

    /// <summary>The approved profile's <c lang="text">agents:</c> block, read per Step launch.</summary>
    public Func<CancellationToken, ValueTask<AgentSettings?>> Approved { get; init; } = static _ => ValueTask.FromResult<AgentSettings?>(null);

    /// <summary>Why this computer may not start an agent (the profile's <c lang="text">workflow.agent.use</c>), or null; read per launch.</summary>
    public Func<AgentId, CancellationToken, ValueTask<Error?>> NotUsable { get; init; } = static (_, _) => ValueTask.FromResult<Error?>(null);

    /// <summary>The variables the live and the approved profile's 'review.credential: env:NAME' read (none for a 'command:' pointer or no credential), emptied in a Step's environment beside the fixed credential variables.</summary>
    public Func<CancellationToken, ValueTask<IReadOnlyList<string>>> ReviewCredentialVariables { get; init; } = static _ => ValueTask.FromResult<IReadOnlyList<string>>([]);

    /// <summary>The launcher.json as read now (problems, dropped entries), or null when nothing is checked.</summary>
    public Func<LauncherConfig>? Config { get; init; }

    /// <summary>The scratch checkouts the holdout evaluator runs in (LN-LCH2).</summary>
    public IScratchCheckouts Scratch { get; init; } = new GitScratchCheckouts();

    /// <summary>The usage reader a catalog entry's 'usage' field names, or null when there is none: the probe reports the target as limited without one.</summary>
    public Func<string, IUsageReader?> Usage { get; init; } = static _ => null;

    /// <summary>The MCP endpoint and repo name for a session working in a repo path, or null when there is none to give (nothing is passed then).</summary>
    public Func<string, CancellationToken, ValueTask<McpTarget?>> McpFor { get; init; } = static (_, _) => ValueTask.FromResult<McpTarget?>(null);

    /// <summary>The current processes, to tell whether one still works in a step's worktree; null when this build can't read them.</summary>
    public Core.Sessions.IProcessTable? Processes { get; init; }

    /// <summary>Marks a launch whose session Sindri's own stop is ending, so its end is recorded as interrupted; false takes the mark back.</summary>
    public Action<LaunchId, bool> Interrupting { get; init; } = static (_, _) => { };

    /// <summary>Records the end of the launch's session when the launch is live; Stop calls it after the host stopped the session.</summary>
    public Func<LaunchId, CancellationToken, ValueTask> EndLive { get; init; } = static (_, _) => ValueTask.CompletedTask;

    /// <summary>Whether a launch has a live session (its 'launches' view row is live); a cursor-config Step replaces a dead launch's .cursor/cli.json and refuses a live one's. Live by default: nothing is replaced unless the product says the launch is gone.</summary>
    public Func<LaunchId, CancellationToken, ValueTask<bool>> IsLive { get; init; } = static (_, _) => ValueTask.FromResult(true);

    /// <summary>Marks a Step's working directory trusted for the agent CLI that asks (claude-code), before it starts; nothing by default.</summary>
    public IAgentTrust Trust { get; init; } = new NoAgentTrust();

    /// <summary>The hosts besides tmux a human open may have used (T3): Stop asks each of them too, since a launch doesn't record its host.</summary>
    public IReadOnlyList<ISessionHost> OtherHosts { get; init; } = [];

    /// <summary>The models an agent offers (the probe's read, model-pick spec §3), or null when no model list is probed: targets then carry none and say nothing about it.</summary>
    public IModelCatalog? Models { get; init; }

    /// <summary>The sandbox step for an unattended launch (sandbox spec §12 SB-5a), or null in a test host with no sandbox step (the agent then runs its argv unconfined); the product always registers one (bubblewrap, Seatbelt or the refusing one).</summary>
    public ISandboxLaunch? Sandbox { get; init; }

    /// <summary>Resolves the effective sandbox mode (<see cref="SandboxMode.Enforce"/> or <see cref="SandboxMode.Off"/>) for a repo path from the approved profile; defaults to <see cref="SandboxDefaults.Mode"/>.</summary>
    public Func<string, CancellationToken, ValueTask<SandboxMode>> SandboxModeFor { get; init; } = static (_, _) => ValueTask.FromResult(SandboxDefaults.Mode);

    /// <summary>The host-side prepare of a Step's worktree (sandbox spec §3.8, SB-11), or null when there is none: the Step then starts with whatever its worktree holds.</summary>
    public IWorkspacePrepare? Prepare { get; init; }

    /// <summary>Why a workflow's start waits for memory, or null to start (L31); a test host holds nothing.</summary>
    public Func<LaunchId, CancellationToken, ValueTask<Error?>> MemoryWait { get; init; } = static (_, _) => ValueTask.FromResult<Error?>(null);

    /// <summary>The worktrees a launch works in, through the profile's 'worktrees.strategy' (git when nothing registers them).</summary>
    public Core.Worktrees.ILaunchWorktrees Worktrees { get; init; } = LaunchWorktrees.Git();

    /// <summary>Finds an agent CLI the way the login shell does; null when it doesn't resolve.</summary>
    public Func<string, CancellationToken, ValueTask<string?>> ResolveBin { get; init; } = BinResolver.Resolve;
}
