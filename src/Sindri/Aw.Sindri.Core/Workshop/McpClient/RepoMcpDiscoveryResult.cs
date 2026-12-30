namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Result of read-only MCP config discovery: sanitized server descriptors and out-of-band authorization headers.</summary>
/// <param name="Servers">Discovered servers sorted by name, containing no secret values.</param>
/// <param name="AuthSecrets">Out-of-band Authorization headers keyed by server name.</param>
public sealed record RepoMcpDiscoveryResult(
    IReadOnlyList<DiscoveredMcpServer> Servers,
    IReadOnlyDictionary<string, string> AuthSecrets);
