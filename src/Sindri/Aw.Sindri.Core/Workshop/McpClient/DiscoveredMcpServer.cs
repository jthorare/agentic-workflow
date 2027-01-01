namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Sanitized metadata for one MCP server discovered from repo or harness config files (contains zero plaintext secrets).</summary>
/// <param name="Name">Configured server name.</param>
/// <param name="Source">Origin config source label (for example 'repo', 'claude', 'gemini', 'codex').</param>
/// <param name="Transport">Stdio or Streamable HTTP.</param>
/// <param name="Command">Executable name or path for stdio servers.</param>
/// <param name="Args">Command-line arguments for stdio servers.</param>
/// <param name="EnvKeys">Sorted environment variable names configured for the server (never values).</param>
/// <param name="Url">Endpoint URL for HTTP servers.</param>
/// <param name="AuthConfigured">True when an Authorization header was present in config (value kept out-of-band).</param>
/// <param name="Fingerprint">SHA-256 hex digest covering transport, command, args, env keys, url, and auth presence.</param>
/// <param name="State">Approval lifecycle state.</param>
public sealed record DiscoveredMcpServer(
    string Name,
    string Source,
    McpTransportKind Transport,
    string Command,
    IReadOnlyList<string> Args,
    IReadOnlyList<string> EnvKeys,
    string Url,
    bool AuthConfigured,
    string Fingerprint,
    McpServerState State = McpServerState.Discovered);
