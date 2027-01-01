using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Infrastructure.Launch.Usage;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Finds the Mate's usage limit (issue 5696): Claude Code's hook writes it into the Mate's folder (and <see cref="ClaudeLimits"/> catches a local-proxy 400 outage in its transcript), and Codex writes it into its own session file. Antigravity gives no sign that Sindri knows.</summary>
/// <param name="folder">The Mate's folder.</param>
/// <param name="codex">Reads Codex's session files.</param>
/// <param name="claude">Reads Claude Code's transcripts for local-proxy outage errors; optional for tests.</param>
internal sealed class MateLimits(MateFolder folder, ICodexLimits codex, ClaudeLimits? claude = null) : IMateLimits
{
    public bool Hit(AgentId agent, DateTimeOffset? since) => agent.Value switch
    {
        "claude-code" => folder.LimitHit() || (claude is not null && since is { } started && claude.Stopped(folder.Path, started)),
        "codex" => since is { } at && codex.Stopped(folder.Path, at),
        _ => false,
    };
}
