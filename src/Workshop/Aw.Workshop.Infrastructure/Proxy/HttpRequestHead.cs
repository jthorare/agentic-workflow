namespace Aw.Workshop.Infrastructure.Proxy;

internal sealed record HttpRequestHead(
    string Method,
    string Target,
    string Version,
    IReadOnlyList<KeyValuePair<string, string>> Headers)
{
    internal string? FirstHeader(string name)
    {
        foreach (var header in Headers)
        {
            if (string.Equals(header.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return header.Value;
            }
        }

        return null;
    }

    internal IEnumerable<string> HeaderValues(string name) =>
        Headers.Where(h => string.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase)).Select(static h => h.Value);

    internal bool TryGetSingleHeader(string name, out string? value)
    {
        value = null;
        var count = 0;
        foreach (var header in Headers)
        {
            if (string.Equals(header.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                value = header.Value;
                count++;
            }
        }

        return count == 1;
    }

    internal bool WantsClose()
    {
        var hasClose = HasConnectionToken("close");
        var hasKeepAlive = HasConnectionToken("keep-alive");
        return string.Equals(Version, "HTTP/1.0", StringComparison.OrdinalIgnoreCase) ? !hasKeepAlive : hasClose;
    }

    internal bool ExpectsContinue() =>
        string.Equals(Version, "HTTP/1.1", StringComparison.Ordinal)
        && string.Equals(FirstHeader("Expect")?.Trim(), "100-continue", StringComparison.OrdinalIgnoreCase);

    internal bool IsWebSocketUpgrade() =>
        string.Equals(FirstHeader("Upgrade")?.Trim(), "websocket", StringComparison.OrdinalIgnoreCase)
        && HasConnectionToken("upgrade");

    private bool HasConnectionToken(string token) =>
        HeaderValues("Connection")
            .SelectMany(static v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Any(t => string.Equals(t, token, StringComparison.OrdinalIgnoreCase));
}
