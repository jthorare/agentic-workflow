using Aw.Kernel;
using Aw.Sindri.Core.Workshop.McpClient;

namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>Read-only discovery of repository and harness MCP configs with zero pre-approval subprocess spawns or network calls.</summary>
internal sealed class RepoMcpDiscovery : IRepoMcpDiscovery
{
    public async ValueTask<Result<RepoMcpDiscoveryResult>> Discover(string repoRoot, string? homeDirectory, CancellationToken cancellationToken)
    {
        var servers = new List<DiscoveredMcpServer>();
        var secrets = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(repoRoot))
        {
            await ReadJsonIfPresent(Path.Combine(repoRoot, ".mcp.json"), "repo", servers, secrets, cancellationToken).ConfigureAwait(false);
        }

        if (!string.IsNullOrWhiteSpace(homeDirectory))
        {
            await ReadJsonIfPresent(Path.Combine(homeDirectory, ".claude.json"), "claude", servers, secrets, cancellationToken).ConfigureAwait(false);
            await ReadJsonIfPresent(Path.Combine(homeDirectory, ".gemini", "config", "mcp_config.json"), "gemini", servers, secrets, cancellationToken).ConfigureAwait(false);
            await ReadCodexIfPresent(Path.Combine(homeDirectory, ".codex", "config.toml"), servers, cancellationToken).ConfigureAwait(false);
        }

        return McpConfigParser.FinalizeResult(servers, secrets);
    }

    private static async Task ReadJsonIfPresent(string path, string source, List<DiscoveredMcpServer> servers, Dictionary<string, string> secrets, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        McpConfigParser.ParseJson(source, text, servers, secrets);
    }

    private static async Task ReadCodexIfPresent(string path, List<DiscoveredMcpServer> servers, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        McpConfigParser.ParseCodexToml(text, servers);
    }
}
