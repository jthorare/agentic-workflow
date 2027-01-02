using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Where and how <see cref="Launcher"/> works (API P10a, U7): its files, the sindri executable it wraps agents in, and its stage bounds.</summary>
/// <param name="Home">Sindri's home: per-launch files live under <c lang="text">launch/</c> in it.</param>
internal sealed record LauncherOptions(string Home)
{
    internal Func<string, int?> ProxyPort { get; set; } = static _ => null;

    internal static string ProxyVariable(string provider) =>
        HostGroups.BaseUrlVariable(string.Equals(provider, "anthropic", StringComparison.Ordinal) ? "claude-code" : "codex");

    /// <summary>The executable the agent runs under (<c lang="text">sindri session wrap</c>), as the host finds it.</summary>
    public string SindriExecutable { get; init; } = "sindri";

    /// <summary>Resolved Sindri home for agent runs. Only a standalone launcher without the app may omit it.</summary>
    public string? SindriHome { get; init; }

    /// <summary>The host start bound: 15 s, since tmux took more than 4 s on a busy Mac. It leaves half of a launch's 30 s for the worktree and the viewer.</summary>
    public TimeSpan HostDeadline { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>The viewer observation window (launcher spec §3: 3 s).</summary>
    public TimeSpan ViewerWindow { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>The per-launch secret hashes: a launcher-owned directory the doctor and the scrubber skip.</summary>
    public string SecretsDirectory => Path.Combine(Home, "launch", "secrets");

    /// <summary>The flat per-launch files the id hook and 'session wrap' share (<c lang="text">&lt;id&gt;.capture.json</c>, <c lang="text">&lt;id&gt;.session-id</c>; launcher L-9).</summary>
    public string LaunchesDirectory => Path.Combine(Home, Core.Launch.LaunchFiles.Directory);

    /// <summary>The launcher's own directory: the per-launch MCP config files (<c lang="text">mcp-&lt;id&gt;.json</c>, 0600, no token) sit in it beside the secrets and policy folders.</summary>
    public string LaunchDirectory => Path.Combine(Home, "launch");

    /// <summary>The holdout evaluator's scratch checkouts (<c lang="text">eval-&lt;id&gt;</c>), removed with the launch (LN-LCH2).</summary>
    public string ScratchDirectory => Path.Combine(Home, "launch", "scratch");

    /// <summary>The per-launch Step policy files (0600, deleted with the launch).</summary>
    public string PolicyDirectory => Path.Combine(Home, "launch", "policy");

    /// <summary>The T3 host's session map: one file per session it started (launcher host kind t3).</summary>
    public string T3Directory => Path.Combine(Home, "launch", "t3");

    /// <summary>The per-launch heartbeat notes written by 'session wrap' (deleted with the launch and swept when stale, issue 6707).</summary>
    public string WrapsDirectory => Path.Combine(Home, "launch", "wraps");
}
