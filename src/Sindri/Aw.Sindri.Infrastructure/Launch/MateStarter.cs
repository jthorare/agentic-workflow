using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Starts the Centralized Mate (<see cref="IMateStarter"/>). The agent is claude-code with <c lang="text">--strict-mcp-config</c> (only the forwarder's server) and <c lang="text">--tools ""</c> (no shell, no file tools),
/// in a folder that is no repo, with a clean environment: HOME, PATH, the agent's own sign-in variables and AW_SINDRI_ONEOFF=1, never Sindri's tokens or GH_TOKEN.
/// </summary>
/// <param name="folder">The Mate's folder.</param>
/// <param name="launch">The launch secret registry.</param>
/// <param name="catalog">The agent catalog.</param>
/// <param name="environment">Where the agent's variables come from.</param>
/// <param name="host">The tmux session host.</param>
internal sealed class MateStarter(MateFolder folder, IMateLaunch launch, IAgentCatalog catalog, IEnvironmentReader environment, ISessionHost host) : IMateStarter
{
    private static readonly AgentId _agent = AgentId.From("claude-code");
    private static readonly TimeSpan _startDeadline = TimeSpan.FromSeconds(4);
    private static readonly HostSize _size = new(120, 40);

    private static readonly string[] _variables =
    [
        "HOME", "PATH", "USER", "LANG", "SHELL", "TERM", "LC_ALL", "LC_CTYPE", "LC_COLLATE", "LC_MESSAGES", "LC_MONETARY", "LC_NUMERIC", "LC_TIME",
        "AW_FLEET_DIR", "AW_STATE_DIR", "CLAUDE_CONFIG_DIR", "ANTHROPIC_API_KEY",
    ];

    private const string Prompt = "You are the Centralized Mate: Sindri's read-only coordinator. You have no shell and no file access. Use the sindri tools to read the boards, PR radar, queue, items, jobs and memory, and answer what the person asks. You cannot change anything; when a change is needed, say which Sindri command or page does it.";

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

        var started = await host.Start(Build(agent, files.Value.Folder, files.Value.McpConfig), _startDeadline, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            launch.Forget();
            return SindriErrors.MateStartFailed.With(started.Error.Message);
        }

        return started.Value;
    }

    private HostSession Build(AgentEntry agent, string workDir, string mcpConfig)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in _variables)
        {
            if (environment.Get(name) is { } value)
            {
                env[name] = value;
            }
        }

        env["AW_SINDRI_ONEOFF"] = "1";
        return new HostSession(MateSession.Name, workDir, [agent.Bin, "--mcp-config", mcpConfig, "--strict-mcp-config", "--tools", string.Empty, "--append-system-prompt", Prompt], env)
        {
            Size = _size,
            RemainOnExit = true,
            CleanEnvironment = true,
            Agent = _agent,
        };
    }
}
