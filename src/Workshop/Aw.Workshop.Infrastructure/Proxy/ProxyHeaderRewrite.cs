using System.Globalization;

namespace Aw.Workshop.Infrastructure.Proxy;

internal static class ProxyHeaderRewrite
{
    internal static List<KeyValuePair<string, string>> BuildUpstreamHeaders(
        string upstreamAuthority,
        HttpRequestHead head,
        string traceparent,
        bool isWebSocket,
        int? bodyLength)
    {
        var headers = new List<KeyValuePair<string, string>>(head.Headers.Count + 4)
        {
            new("Host", upstreamAuthority),
            new("traceparent", traceparent),
        };
        foreach (var header in head.Headers)
        {
            AppendFilteredRequestHeader(headers, header, isWebSocket);
        }

        if (!isWebSocket)
        {
            headers.Add(new KeyValuePair<string, string>("Connection", "close"));
            if (bodyLength is { } len)
            {
                headers.Add(new KeyValuePair<string, string>("Content-Length", len.ToString(CultureInfo.InvariantCulture)));
            }
        }

        return headers;
    }

    internal static List<KeyValuePair<string, string>> FilterClientResponseHeaders(HttpResponseHead head)
    {
        var headers = new List<KeyValuePair<string, string>>(head.Headers.Count);
        foreach (var header in head.Headers)
        {
            if (string.Equals(header.Key, "Connection", StringComparison.OrdinalIgnoreCase)
                || string.Equals(header.Key, "Keep-Alive", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            headers.Add(header);
        }

        return headers;
    }

    private static void AppendFilteredRequestHeader(List<KeyValuePair<string, string>> target, KeyValuePair<string, string> header, bool isWebSocket)
    {
        if (string.Equals(header.Key, "Host", StringComparison.OrdinalIgnoreCase)
            || string.Equals(header.Key, "traceparent", StringComparison.OrdinalIgnoreCase)
            || string.Equals(header.Key, ProxyAuth.TokenHeaderName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!isWebSocket && IsHopByHopRequestHeader(header.Key))
        {
            return;
        }

        if (string.Equals(header.Key, "Cookie", StringComparison.OrdinalIgnoreCase))
        {
            if (ProxyAuth.StripProxyCookie(header.Value) is { } cleanCookie)
            {
                target.Add(new KeyValuePair<string, string>("Cookie", cleanCookie));
            }

            return;
        }

        target.Add(header);
    }

    private static bool IsHopByHopRequestHeader(string name) =>
        string.Equals(name, "Connection", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "Keep-Alive", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "Expect", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "Proxy-Connection", StringComparison.OrdinalIgnoreCase);
}
