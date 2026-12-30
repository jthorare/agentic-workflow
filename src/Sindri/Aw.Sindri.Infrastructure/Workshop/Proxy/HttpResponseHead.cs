using System.Globalization;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed record HttpResponseHead(
    string StatusLine,
    int StatusCode,
    IReadOnlyList<KeyValuePair<string, string>> Headers)
{
    internal bool IsChunked() =>
        Headers.Any(static h =>
            string.Equals(h.Key, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
            && h.Value.Contains("chunked", StringComparison.OrdinalIgnoreCase));

    internal long? ContentLength()
    {
        foreach (var header in Headers)
        {
            if (string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase)
                && long.TryParse(header.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var len)
                && len >= 0)
            {
                return len;
            }
        }

        return null;
    }

    internal bool HasNoBody(string requestMethod) =>
        string.Equals(requestMethod, "HEAD", StringComparison.OrdinalIgnoreCase)
        || StatusCode is (>= 100 and < 200) or 204 or 304;
}
