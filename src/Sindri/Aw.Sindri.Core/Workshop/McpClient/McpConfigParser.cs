using System.Text.Json;

namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Pure parser for JSON (.mcp.json, .claude.json, mcp_config.json) and Codex TOML MCP configs; strips secrets into an out-of-band map.</summary>
public static class McpConfigParser
{
    private static readonly string[] _ignoredServers = ["sindri", "sindri-launch"];

    /// <summary>Parses a JSON MCP configuration document containing a top-level 'mcpServers' object.</summary>
    /// <param name="source">Source label (for example 'repo', 'claude', 'gemini').</param>
    /// <param name="json">Raw JSON text.</param>
    /// <param name="servers">Accumulated discovered servers (deduplicated by name).</param>
    /// <param name="authSecrets">Accumulated out-of-band Authorization header values keyed by server name.</param>
    public static void ParseJson(string source, string json, IList<DiscoveredMcpServer> servers, IDictionary<string, string> authSecrets)
    {
        ArgumentNullException.ThrowIfNull(servers);
        ArgumentNullException.ThrowIfNull(authSecrets);
        if (string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("mcpServers", out var root) || root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            foreach (var entry in root.EnumerateObject())
            {
                AddJsonServer(source, entry.Name, entry.Value, servers, authSecrets);
            }
        }
        catch (JsonException)
        {
            // malformed external config files are skipped cleanly during read-only discovery
        }
    }

    /// <summary>Parses a Codex TOML configuration containing '[mcp_servers.&lt;name&gt;]' sections.</summary>
    /// <param name="toml">Raw TOML text.</param>
    /// <param name="servers">Accumulated discovered servers (deduplicated by name).</param>
    public static void ParseCodexToml(string toml, IList<DiscoveredMcpServer> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);
        if (string.IsNullOrWhiteSpace(toml))
        {
            return;
        }

        TomlBuilder? current = null;
        foreach (var rawLine in toml.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                FlushToml(current, servers);
                current = BeginTomlSection(line[1..^1].Trim());
                continue;
            }

            ApplyTomlField(current, line);
        }

        FlushToml(current, servers);
    }

    /// <summary>Finalizes discovery by sorting servers by name and ensuring every fingerprint is populated.</summary>
    /// <param name="servers">Collected servers.</param>
    /// <param name="authSecrets">Collected out-of-band secrets.</param>
    /// <returns>Sorted discovery result.</returns>
    public static RepoMcpDiscoveryResult FinalizeResult(IEnumerable<DiscoveredMcpServer> servers, IReadOnlyDictionary<string, string> authSecrets)
    {
        ArgumentNullException.ThrowIfNull(servers);
        ArgumentNullException.ThrowIfNull(authSecrets);
        var sorted = servers
            .Select(static s => string.IsNullOrEmpty(s.Fingerprint) ? s with { Fingerprint = McpServerFingerprint.Compute(s) } : s)
            .OrderBy(static s => s.Name, StringComparer.Ordinal)
            .ToArray();
        return new RepoMcpDiscoveryResult(sorted, authSecrets);
    }

    private static void AddJsonServer(string source, string name, JsonElement element, IList<DiscoveredMcpServer> servers, IDictionary<string, string> authSecrets)
    {
        if (element.ValueKind != JsonValueKind.Object || IsIgnoredOrSeen(name, servers))
        {
            return;
        }

        var command = ReadString(element, "command");
        var url = ReadString(element, "url");
        if (command.Length == 0 && url.Length == 0)
        {
            return;
        }

        var args = ReadStringArray(element, "args");
        var envKeys = ReadSortedObjectKeys(element, "env");
        var auth = ReadAuthHeader(element);
        if (auth.Length > 0)
        {
            authSecrets[name] = auth;
        }

        var transport = url.Length > 0 ? McpTransportKind.Http : McpTransportKind.Stdio;
        var draft = new DiscoveredMcpServer(name, source, transport, command, args, envKeys, url, auth.Length > 0, string.Empty);
        servers.Add(draft with { Fingerprint = McpServerFingerprint.Compute(draft) });
    }

    private static bool IsIgnoredOrSeen(string name, IList<DiscoveredMcpServer> servers) =>
        string.IsNullOrWhiteSpace(name)
        || _ignoredServers.Contains(name, StringComparer.OrdinalIgnoreCase)
        || servers.Any(s => string.Equals(s.Name, name, StringComparison.Ordinal));

    private static string ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static string[] ReadStringArray(JsonElement element, string property) =>
        element.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.Array
            ? [.. v.EnumerateArray().Where(static x => x.ValueKind == JsonValueKind.String).Select(static x => x.GetString() ?? string.Empty)]
            : [];

    private static string[] ReadSortedObjectKeys(JsonElement element, string property) =>
        element.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.Object
            ? [.. v.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal)]
            : [];

    private static string ReadAuthHeader(JsonElement element)
    {
        if (!element.TryGetProperty("headers", out var h) || h.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        foreach (var prop in h.EnumerateObject())
        {
            if (string.Equals(prop.Name, "Authorization", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
            {
                return prop.Value.GetString() ?? string.Empty;
            }
        }

        return string.Empty;
    }

    private static TomlBuilder? BeginTomlSection(string header)
    {
        const string prefix = "mcp_servers.";
        if (!header.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = header[prefix.Length..];
        if (rest.Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        var name = StripQuotes(rest);
        return string.IsNullOrWhiteSpace(name) ? null : new TomlBuilder(name);
    }

    private static void ApplyTomlField(TomlBuilder? current, string line)
    {
        if (current is null)
        {
            return;
        }

        var eq = line.IndexOf('=', StringComparison.Ordinal);
        if (eq <= 0)
        {
            return;
        }

        var key = line[..eq].Trim();
        var value = line[(eq + 1)..].Trim();
        if (string.Equals(key, "command", StringComparison.Ordinal) && TryParseJsonString(value, out var cmd))
        {
            current.Command = cmd;
        }
        else if (string.Equals(key, "url", StringComparison.Ordinal) && TryParseJsonString(value, out var url))
        {
            current.Url = url;
        }
        else if (string.Equals(key, "args", StringComparison.Ordinal) && TryParseJsonStringList(value, out var args))
        {
            current.Args = args;
        }
    }

    private static void FlushToml(TomlBuilder? current, IList<DiscoveredMcpServer> servers)
    {
        if (current is null || (current.Command.Length == 0 && current.Url.Length == 0) || IsIgnoredOrSeen(current.Name, servers))
        {
            return;
        }

        var transport = current.Url.Length > 0 ? McpTransportKind.Http : McpTransportKind.Stdio;
        var draft = new DiscoveredMcpServer(current.Name, "codex", transport, current.Command, current.Args, [], current.Url, AuthConfigured: false, string.Empty);
        servers.Add(draft with { Fingerprint = McpServerFingerprint.Compute(draft) });
    }

    private static string StripQuotes(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"' ? trimmed[1..^1] : trimmed;
    }

    private static bool TryParseJsonString(string raw, out string parsed)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.String)
            {
                parsed = doc.RootElement.GetString() ?? string.Empty;
                return true;
            }
        }
        catch (JsonException)
        {
            // ignore non-string TOML literals
        }

        parsed = string.Empty;
        return false;
    }

    private static bool TryParseJsonStringList(string raw, out string[] parsed)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                parsed = [.. doc.RootElement.EnumerateArray().Where(static x => x.ValueKind == JsonValueKind.String).Select(static x => x.GetString() ?? string.Empty)];
                return true;
            }
        }
        catch (JsonException)
        {
            // ignore non-array TOML literals
        }

        parsed = [];
        return false;
    }

    private sealed class TomlBuilder(string name)
    {
        public string Name { get; } = name;

        public string Command { get; set; } = string.Empty;

        public string Url { get; set; } = string.Empty;

        public string[] Args { get; set; } = [];
    }
}
