using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Mcp;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Starts the Centralized Mate (<see cref="IMateStarter"/>) using the live profile's configured harness
/// (<c lang="text">workflow.agent.target</c>: <c lang="text">antigravity</c>, <c lang="text">codex</c>, or
/// <c lang="text">claude-code</c> by default) wired to its dedicated cross-board <c lang="text">/sindri/mate/mcp</c>
/// orchestrator forwarder, running natively inside Rex (<see cref="IMateRexHost"/>) when Rex is answering
/// (preserving full 24-bit VT colors and direct Rex.app interoperability) and falling back to tmux with
/// <c lang="text">TERM=tmux-256color</c> + <c lang="text">COLORTERM=truecolor</c> when Rex is unavailable.
/// </summary>
internal sealed class MateStarter(
    MateFolder folder,
    IMateLaunch launch,
    IAgentCatalog catalog,
    IEnvironmentReader environment,
    ISessionHost host,
    IMateRexHost? rexHost = null,
    IProfileSource? profile = null) : IMateStarter
{
    private static readonly AgentId _claudeCode = AgentId.From("claude-code");
    private static readonly AgentId _antigravity = AgentId.From("antigravity");
    private static readonly AgentId _codex = AgentId.From("codex");
    private static readonly TimeSpan _startDeadline = TimeSpan.FromSeconds(4);
    private static readonly HostSize _size = new(120, 40);

    private static readonly string[] _variables =
    [
        "HOME", "PATH", "USER", "LANG", "SHELL", "LC_ALL", "LC_CTYPE", "LC_COLLATE", "LC_MESSAGES", "LC_MONETARY", "LC_NUMERIC", "LC_TIME",
        "AW_FLEET_DIR", "AW_STATE_DIR",
        "CLAUDE_CONFIG_DIR", "ANTHROPIC_API_KEY",
        "CODEX_HOME", "OPENAI_API_KEY",
        "GEMINI_API_KEY",
    ];

    private const string Prompt = "You are Sindri's Orchestrator Mate: Joi's dedicated cross-board coordinator and orchestrator of labor. Your sindri MCP server sees every board, card, workflow, PR radar, queue, item, project, and memory across all repos without needing a repo header. You can create and sync boards, create/move/update cards, run/cancel/answer workflows, launch agents, run /withInterview and /system-design to spec projects, and triage PRs and pending questions.";

    private const string AntigravityPrompt = Prompt + "\n\n## Sindri MCP Server\n\nUse the `sindri-mate_sindri` MCP server (loaded from this workspace's `sindri-mate` plugin) for all cross-board Sindri tools (`board_*`, `sindri_*`, `workflow_*`, `agents_*`, `memory_*`, `pr_wait`, `worktree_*`, `context_*`) instead of the repo-scoped global `sindri` server. Your owner MCP servers (such as `linear`) remain directly available.\n";

    public async ValueTask<Result<HostRef>> Start(int forwarderPort, CancellationToken cancellationToken)
    {
        var target = await ResolveTarget(cancellationToken).ConfigureAwait(false);
        if (catalog.Resolve(target) is not { } agent)
        {
            return SindriErrors.MateStartFailed.With($"the agent catalog has no {target.Value} entry");
        }

        var files = folder.Prepare(forwarderPort, target, AgentsDocFor(target));
        if (files.IsError)
        {
            return files.Error;
        }

        if (launch.Mint().IsError)
        {
            return SindriErrors.MateStartFailed.With("the launch secret could not be written");
        }

        var argv = Argv(agent, files.Value.McpConfig, forwarderPort);
        return await StartHost(target, files.Value.Folder, argv, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<AgentId> ResolveTarget(CancellationToken cancellationToken)
    {
        if (profile is null)
        {
            return _claudeCode;
        }

        var loaded = await profile.Load(cancellationToken).ConfigureAwait(false);
        return loaded.IsError ? _claudeCode : MapTarget(loaded.Value.Profile.Workflow?.Agent?.Target);
    }

    private static AgentId MapTarget(AgentId? target) => target?.Value switch
    {
        "antigravity" => _antigravity,
        "codex" => _codex,
        _ => _claudeCode,
    };

    private static string? AgentsDocFor(AgentId target) => target.Value switch
    {
        "antigravity" => AntigravityPrompt,
        "codex" => Prompt + "\n",
        _ => null,
    };

    private async ValueTask<Result<HostRef>> StartHost(AgentId target, string folderPath, string[] argv, CancellationToken cancellationToken)
    {
        if (rexHost is not null)
        {
            var rexStarted = await rexHost.Start(folderPath, argv, RexEnv(), cancellationToken).ConfigureAwait(false);
            if (rexStarted.IsError)
            {
                launch.Forget();
                return rexStarted.Error;
            }

            if (rexStarted.Value is not null)
            {
                return new HostRef(HostKind.Tmux, MateSession.Name);
            }
        }

        var started = await host.Start(BuildTmux(target, folderPath, argv), _startDeadline, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            launch.Forget();
            return SindriErrors.MateStartFailed.With(started.Error.Message);
        }

        return started.Value;
    }

    private static string[] Argv(AgentEntry agent, string mcpConfig, int forwarderPort)
    {
        string[] argv = agent.Id.Value switch
        {
            "antigravity" => [agent.Bin],
            "codex" => [agent.Bin, "-c", $"mcp_servers.{McpScope.ServerName}.url={McpLaunchConfig.Toml(MateFolder.ForwarderUrl(forwarderPort))}"],
            _ => [agent.Bin, "--mcp-config", mcpConfig, "--strict-mcp-config", "--append-system-prompt", Prompt],
        };
        return [.. BypassFlags.AfterBin(argv, agent)];
    }

    private static Dictionary<string, string> RexEnv() => new(StringComparer.Ordinal)
    {
        ["TERM"] = "xterm-256color",
        ["COLORTERM"] = "truecolor",
    };

    private HostSession BuildTmux(AgentId target, string workDir, string[] argv)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in _variables)
        {
            if (environment.Get(name) is { } value)
            {
                env[name] = value;
            }
        }

        var term = environment.Get("TERM");
        env["TERM"] = string.IsNullOrWhiteSpace(term) || string.Equals(term, "dumb", StringComparison.OrdinalIgnoreCase) ? "tmux-256color" : term;
        env["COLORTERM"] = "truecolor";
        return new HostSession(MateSession.Name, workDir, argv, env)
        {
            Size = _size,
            RemainOnExit = true,
            CleanEnvironment = true,
            Agent = target,
        };
    }
}
