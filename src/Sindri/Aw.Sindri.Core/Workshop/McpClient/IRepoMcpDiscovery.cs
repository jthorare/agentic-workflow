using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Port: read-only discovery of repository and harness MCP server configurations (zero pre-approval spawns or network calls).</summary>
public interface IRepoMcpDiscovery
{
    /// <summary>Reads MCP config files from <paramref name="repoRoot"/> and optional <paramref name="homeDirectory"/> without spawning any process.</summary>
    /// <param name="repoRoot">Repository root directory to inspect for '.mcp.json'.</param>
    /// <param name="homeDirectory">Optional user home directory for harness config files.</param>
    /// <param name="cancellationToken">Cancels file reads.</param>
    /// <returns>Sanitized server descriptors and out-of-band Authorization headers.</returns>
    public ValueTask<Result<RepoMcpDiscoveryResult>> Discover(string repoRoot, string? homeDirectory, CancellationToken cancellationToken);
}
