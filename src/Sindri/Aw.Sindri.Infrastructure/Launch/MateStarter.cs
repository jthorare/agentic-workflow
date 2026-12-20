using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Starts the Centralized Mate (<see cref="IMateStarter"/>): claude-code with its dedicated cross-board
/// <c lang="text">/sindri/mate/mcp</c> orchestrator registration (<c lang="text">--strict-mcp-config</c>),
/// running natively inside Rex (<see cref="IMateRexHost"/>) when Rex is answering (preserving full 24-bit VT
/// colors and direct Rex.app interoperability) and falling back to tmux with <c lang="text">TERM=tmux-256color</c>
/// + <c lang="text">COLORTERM=truecolor</c> when Rex is unavailable.
/// </summary>
internal sealed class MateStarter(
    MateFolder folder,
    IMateLaunch launch,
    IAgentCatalog catalog,
    IEnvironmentReader environment,
    ISessionHost host,
    IMateRexHost? rexHost = null) : IMateStarter
{
    private static readonly AgentId _agent = AgentId.From("claude-code");
    private static readonly TimeSpan _startDeadline = TimeSpan.FromSeconds(4);
    private static readonly HostSize _size = new(120, 40);

    private static readonly string[] _variables =
    [
        "HOME", "PATH", "USER", "LANG", "SHELL", "LC_ALL", "LC_CTYPE", "LC_COLLATE", "LC_MESSAGES", "LC_MONETARY", "LC_NUMERIC", "LC_TIME",
        "AW_FLEET_DIR", "AW_STATE_DIR", "CLAUDE_CONFIG_DIR", "ANTHROPIC_API_KEY",
    ];

    private const string Prompt = "You are Sindri's Orchestrator Mate: Joi's dedicated cross-board coordinator and orchestrator of labor. Your sindri MCP server sees every board, card, workflow, PR radar, queue, item, project, and memory across all repos without needing a repo header. You can create and sync boards, create/move/update cards, run/cancel/answer workflows, launch agents, run /withInterview and /system-design to spec projects, and triage PRs and pending questions.";

    public async ValueTask<Result<HostRef>> Start(int forwarderPort, CancellationToken cancellationToken)
    {
        if (catalog.Resolve(_agent) is not { } agent)
        {
            return SindriErrors.MateStartFailed.With("the agent catalog has no claude-code entry");
        }

        var files = folder.Prepare(forwarderPort);
        if (files.IsError)
        {
            return files.Error;
        }

        if (launch.Mint().IsError)
        {
            return SindriErrors.MateStartFailed.With("the launch secret could not be written");
        }

        var argv = Argv(agent, files.Value.McpConfig);
        return await StartHost(files.Value.Folder, argv, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<HostRef>> StartHost(string folderPath, string[] argv, CancellationToken cancellationToken)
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

        var started = await host.Start(BuildTmux(folderPath, argv), _startDeadline, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            launch.Forget();
            return SindriErrors.MateStartFailed.With(started.Error.Message);
        }

        return started.Value;
    }

    private static string[] Argv(AgentEntry agent, string mcpConfig) =>
        [agent.Bin, "--mcp-config", mcpConfig, "--strict-mcp-config", "--append-system-prompt", Prompt];

    private static Dictionary<string, string> RexEnv() => new(StringComparer.Ordinal)
    {
        ["TERM"] = "xterm-256color",
        ["COLORTERM"] = "truecolor",
        ["AW_SINDRI_ONEOFF"] = "1",
    };

    private HostSession BuildTmux(string workDir, string[] argv)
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
        env["AW_SINDRI_ONEOFF"] = "1";
        return new HostSession(MateSession.Name, workDir, argv, env)
        {
            Size = _size,
            RemainOnExit = true,
            CleanEnvironment = true,
            Agent = _agent,
        };
    }
}
