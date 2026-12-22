using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox.Launch;

/// <summary>Reads registered HTTP/HTTPS MCP hostnames from the target agent's MCP config files on the host so the sandbox egress allowlist can permit them.</summary>
internal static class HostMcpConfigReader
{
    internal static IReadOnlyList<string>? Read(AgentId target, PreparedLogin login, SandboxHostFacts host, string repoPath)
    {
        ArgumentNullException.ThrowIfNull(login);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(repoPath);

        var hosts = new HashSet<string>(StringComparer.Ordinal);
        switch (target.Value)
        {
            case "antigravity":
                AddJson(Path.Combine(host.Home, ".gemini", "config", "mcp_config.json"), projectPath: null, hosts);
                break;
            case "claude-code":
                AddJson(ClaudeConfigPath(login, host), repoPath, hosts);
                break;
            case "codex":
                AddToml(CodexConfigPath(login, host), hosts);
                AddToml(Path.Combine(repoPath, ".codex", "config.toml"), hosts);
                break;
            case "cursor":
                AddJson(Path.Combine(host.Home, ".cursor", "mcp.json"), projectPath: null, hosts);
                AddJson(Path.Combine(repoPath, ".cursor", "mcp.json"), projectPath: null, hosts);
                break;
            default:
                break;
        }

        return hosts.Count == 0 ? null : [.. hosts.Order(StringComparer.Ordinal)];
    }

    private static string ClaudeConfigPath(PreparedLogin login, SandboxHostFacts host)
    {
        if (login.Source == ModelLoginSource.SeparateLogin
            && login.Environment.TryGetValue("CLAUDE_CONFIG_DIR", out var separateDir)
            && separateDir.Length > 0)
        {
            return Path.Combine(separateDir, ".claude.json");
        }

        if (host.Environment.TryGetValue("CLAUDE_CONFIG_DIR", out var configured) && configured.Length > 0)
        {
            return Path.Combine(configured, ".claude.json");
        }

        return Path.Combine(host.Home, ".claude.json");
    }

    private static string CodexConfigPath(PreparedLogin login, SandboxHostFacts host)
    {
        if (login.Source == ModelLoginSource.SeparateLogin
            && login.Environment.TryGetValue("CODEX_HOME", out var separateDir)
            && separateDir.Length > 0)
        {
            return Path.Combine(separateDir, "config.toml");
        }

        if (host.Environment.TryGetValue("CODEX_HOME", out var configured) && configured.Length > 0)
        {
            return Path.Combine(configured, "config.toml");
        }

        return Path.Combine(host.Home, ".codex", "config.toml");
    }

    private static void AddJson(string path, string? projectPath, HashSet<string> hosts)
    {
        if (ReadText(path) is not { } text)
        {
            return;
        }

        foreach (var host in McpHostExtractor.ExtractFromJson(text, projectPath))
        {
            _ = hosts.Add(host);
        }
    }

    private static void AddToml(string path, HashSet<string> hosts)
    {
        if (ReadText(path) is not { } text)
        {
            return;
        }

        foreach (var host in McpHostExtractor.ExtractFromToml(text))
        {
            _ = hosts.Add(host);
        }
    }

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
