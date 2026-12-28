using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>Extracts valid external HTTP/HTTPS hostnames from agent MCP configuration files (<c lang="text">mcp_config.json</c>, <c lang="text">.claude.json</c>, <c lang="text">config.toml</c>).</summary>
public static partial class McpHostExtractor
{
    private static readonly string[] _jsonUrlProperties = ["url", "serverUrl", "httpUrl"];
    private static readonly string[] _tomlUrlKeys = ["url", "server_url", "http_url"];

    /// <summary>Extracts sorted, unique external HTTP/HTTPS hostnames from a JSON MCP config (<c lang="text">mcp_config.json</c> or <c lang="text">.claude.json</c>).</summary>
    /// <param name="json">The raw JSON text.</param>
    /// <param name="projectPath">Optional checkout path used to scope <c lang="text">.claude.json</c>'s <c lang="text">projects</c> map; null scans all project scopes.</param>
    /// <returns>The valid external hostnames, sorted ordinally.</returns>
    public static IReadOnlyList<string> ExtractFromJson(string json, string? projectPath = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            var hosts = new HashSet<string>(StringComparer.Ordinal);
            CollectFromJsonScope(root, hosts);
            CollectFromProjects(root, projectPath?.TrimEnd('/'), hosts);
            return [.. hosts.Order(StringComparer.Ordinal)];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Extracts sorted, unique external HTTP/HTTPS hostnames from a Codex <c lang="text">config.toml</c>.</summary>
    /// <param name="toml">The raw TOML text.</param>
    /// <returns>The valid external hostnames, sorted ordinally.</returns>
    public static IReadOnlyList<string> ExtractFromToml(string toml)
    {
        ArgumentNullException.ThrowIfNull(toml);
        if (string.IsNullOrWhiteSpace(toml))
        {
            return [];
        }

        var hosts = new HashSet<string>(StringComparer.Ordinal);
        var table = string.Empty;
        foreach (var raw in toml.Split('\n'))
        {
            var line = Uncommented(raw).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                table = Key(line.Trim('[', ']'));
                continue;
            }

            ProcessTomlAssignment(table, line, hosts);
        }

        return [.. hosts.Order(StringComparer.Ordinal)];
    }

    /// <summary>Extracts a normalized external host name from an HTTP/HTTPS URL, rejecting loopback, link-local, and invalid hosts.</summary>
    /// <param name="rawUrl">The URL string from an MCP config entry.</param>
    /// <param name="host">The normalized lowercase host name when valid.</param>
    /// <returns>True when <paramref name="rawUrl"/> names a valid external HTTP/HTTPS host.</returns>
    public static bool TryExtractHost(string? rawUrl, out string host)
    {
        host = string.Empty;
        if (ParseHttpUri(rawUrl) is not { } uri)
        {
            return false;
        }

        var candidate = uri.IdnHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (IsDisallowedHost(candidate) || SandboxRules.HostProblem(candidate) is not null)
        {
            return false;
        }

        host = candidate;
        return true;
    }

    private static Uri? ParseHttpUri(string? rawUrl) =>
        !string.IsNullOrWhiteSpace(rawUrl)
        && Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var parsed)
        && (string.Equals(parsed.Scheme, "http", StringComparison.OrdinalIgnoreCase)
            || string.Equals(parsed.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            ? parsed
            : null;

    private static bool IsDisallowedHost(string host) =>
        host.Length == 0
        || string.Equals(host, "localhost", StringComparison.Ordinal)
        || host.EndsWith(".localhost", StringComparison.Ordinal)
        || IsLoopbackOrUnspecifiedIpv4(host);

    private static bool IsLoopbackOrUnspecifiedIpv4(string host)
    {
        var parts = host.Split('.');
        if (parts.Length != 4)
        {
            return false;
        }

        var octets = new int[4];
        for (var i = 0; i < 4; i++)
        {
            if (parts[i].Length is 0 or > 3 || !parts[i].All(char.IsAsciiDigit))
            {
                return false;
            }

            var value = int.Parse(parts[i], CultureInfo.InvariantCulture);
            if (value > 255)
            {
                return false;
            }

            octets[i] = value;
        }

        return octets[0] is 0 or 127;
    }

    private static void CollectFromProjects(JsonElement root, string? normalizedProject, HashSet<string> hosts)
    {
        if (!root.TryGetProperty("projects", out var projects) || projects.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var project in projects.EnumerateObject())
        {
            if (normalizedProject is null || string.Equals(project.Name.TrimEnd('/'), normalizedProject, StringComparison.Ordinal))
            {
                CollectFromJsonScope(project.Value, hosts);
            }
        }
    }

    private static void CollectFromJsonScope(JsonElement scope, HashSet<string> hosts)
    {
        if (scope.ValueKind != JsonValueKind.Object || !scope.TryGetProperty("mcpServers", out var servers) || servers.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var server in servers.EnumerateObject())
        {
            CollectFromServerObject(server.Value, hosts);
        }
    }

    private static void CollectFromServerObject(JsonElement server, HashSet<string> hosts)
    {
        if (server.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var property in _jsonUrlProperties)
        {
            if (server.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && TryExtractHost(value.GetString(), out var host))
            {
                _ = hosts.Add(host);
            }
        }
    }

    private static void ProcessTomlAssignment(string table, string line, HashSet<string> hosts)
    {
        var equals = line.IndexOf('=', StringComparison.Ordinal);
        if (equals <= 0)
        {
            return;
        }

        var key = Key(line[..equals]);
        var value = line[(equals + 1)..].Trim();
        var full = table.Length == 0 ? key : table + "." + key;
        if (IsMcpUrlKey(full))
        {
            if (ParseTomlString(value) is { } url && TryExtractHost(url, out var host))
            {
                _ = hosts.Add(host);
            }
        }
        else if (IsMcpTableKey(full) && value.StartsWith('{'))
        {
            CollectInlineTomlUrls(value, hosts);
        }
    }

    private static bool IsMcpTableKey(string fullKey) =>
        string.Equals(fullKey, "mcp_servers", StringComparison.Ordinal) || fullKey.StartsWith("mcp_servers.", StringComparison.Ordinal);

    private static bool IsMcpUrlKey(string fullKey)
    {
        if (!fullKey.StartsWith("mcp_servers.", StringComparison.Ordinal))
        {
            return false;
        }

        var lastDot = fullKey.LastIndexOf('.');
        return lastDot > "mcp_servers.".Length - 1 && _tomlUrlKeys.Contains(fullKey[(lastDot + 1)..], StringComparer.Ordinal);
    }

    private static void CollectInlineTomlUrls(string inlineTable, HashSet<string> hosts)
    {
        try
        {
            foreach (Match match in InlineUrl.Matches(inlineTable))
            {
                var raw = match.Groups["dq"].Success
                    ? UnescapeTomlBasic(match.Groups["dq"].Value)
                    : match.Groups["sq"].Value;
                if (TryExtractHost(raw, out var host))
                {
                    _ = hosts.Add(host);
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Ignore pathological inline tables rather than failing launch planning.
        }
    }

    private static string? ParseTomlString(string value)
    {
        if (value.Length < 2)
        {
            return null;
        }

        if (value[0] == '"' && value[^1] == '"')
        {
            return UnescapeTomlBasic(value[1..^1]);
        }

        return value[0] == '\'' && value[^1] == '\'' ? value[1..^1] : null;
    }

    private static string UnescapeTomlBasic(string text) =>
        text.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);

    private static string Key(string key) => string.Join('.', key.Split('.').Select(static part => part.Trim().Trim('"', '\'')));

    private static string Uncommented(string line)
    {
        var quote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quote == '\0' && c == '#')
            {
                return line[..i];
            }

            if (quote == '"' && c == '\\' && i + 1 < line.Length)
            {
                i++;
                continue;
            }

            quote = quote == '\0' && c is '"' or '\'' ? c : quote == c ? '\0' : quote;
        }

        return line;
    }

    [GeneratedRegex("""(?:^|[{,\s])(?:url|server_url|http_url)\s*=\s*(?:"(?<dq>(?:[^"\\]|\\.)*)"|'(?<sq>[^']*)')""", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex InlineUrl { get; }
}
