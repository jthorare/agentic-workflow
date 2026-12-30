using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Minimal loopback HTTP/1.1 header framing, host/origin checks, and constant-time bearer auth.</summary>
internal static class LoopbackOtelHttp
{
    internal const int MaxHeaderBytes = 16 * 1024;

    private static readonly HashSet<string> _singletonHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host",
        "Content-Length",
        "Origin",
        "Authorization",
        "Transfer-Encoding",
        "Content-Encoding",
    };

    internal static async ValueTask<OtelHttpRequest?> ReadHeadersAsync(NetworkStream stream, MemoryStream leftover, CancellationToken cancellationToken)
    {
        var headerBytes = await ReadHeaderBlockAsync(stream, leftover, cancellationToken).ConfigureAwait(false);
        if (headerBytes is null)
        {
            return null;
        }

        var text = Encoding.ASCII.GetString(headerBytes);
        var lines = text.Split("\r\n", StringSplitOptions.None);
        if (lines.Length == 0)
        {
            return null;
        }

        var requestLine = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (requestLine.Length < 3)
        {
            return null;
        }

        var headers = ParseHeaders(lines.AsSpan(1));
        return headers is null ? null : new OtelHttpRequest(requestLine[0], StripQuery(requestLine[1]), headers);
    }

    internal static bool IsLoopbackHost(string? hostHeader, int boundPort)
    {
        if (string.IsNullOrWhiteSpace(hostHeader) || !TrySplitHostPort(hostHeader.Trim(), out var host, out var port))
        {
            return false;
        }

        var isLocalName = string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
            || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "[::1]", StringComparison.Ordinal);

        return isLocalName && (port is null || port.Value == boundPort);
    }

    internal static bool IsAllowedOrigin(string? originHeader)
    {
        if (string.IsNullOrWhiteSpace(originHeader))
        {
            return true;
        }

        if (!Uri.TryCreate(originHeader.Trim(), UriKind.Absolute, out var uri) || HasDisallowedOriginParts(uri))
        {
            return false;
        }

        var isHttp = string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase);

        return isHttp && IsLoopbackHostName(uri.DnsSafeHost);
    }

    internal static bool IsValidBearerToken(string? authHeader, byte[] expectedTokenHash)
    {
        if (string.IsNullOrWhiteSpace(authHeader))
        {
            return false;
        }

        var trimmed = authHeader.Trim();
        if (!trimmed.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = trimmed["Bearer ".Length..].Trim();
        if (token.Length == 0)
        {
            return false;
        }

        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedTokenHash);
    }

    internal static async ValueTask WriteResponseAsync(NetworkStream stream, int statusCode, string reason, string body, CancellationToken cancellationToken)
    {
        var payload = Encoding.UTF8.GetBytes(body);
        var authLine = statusCode == 401 ? "WWW-Authenticate: Bearer\r\n" : string.Empty;
        var head = "HTTP/1.1 " + statusCode.ToString(CultureInfo.InvariantCulture) + " " + reason + "\r\n"
            + authLine
            + "Content-Type: application/json\r\n"
            + "Content-Length: " + payload.Length.ToString(CultureInfo.InvariantCulture) + "\r\n"
            + "Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<byte[]?> ReadHeaderBlockAsync(NetworkStream stream, MemoryStream leftover, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var accumulated = new MemoryStream();
        while (accumulated.Length <= MaxHeaderBytes)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return null;
            }

            accumulated.Write(buffer.AsSpan(0, read));
            var span = accumulated.GetBuffer().AsSpan(0, (int)accumulated.Length);
            var end = span.IndexOf("\r\n\r\n"u8);
            if (end >= 0)
            {
                CopyLeftover(span[(end + 4)..], leftover);
                return span[..end].ToArray();
            }
        }

        return null;
    }

    private static void CopyLeftover(ReadOnlySpan<byte> tail, MemoryStream leftover)
    {
        if (tail.IsEmpty)
        {
            return;
        }

        leftover.Write(tail);
        leftover.Position = 0;
    }

    private static Dictionary<string, string>? ParseHeaders(ReadOnlySpan<string> lines)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                return null;
            }

            var name = line[..colon].Trim();
            if (headers.ContainsKey(name) && IsSingletonHeader(name))
            {
                return null;
            }

            headers[name] = line[(colon + 1)..].Trim();
        }

        return headers.ContainsKey("Transfer-Encoding") && headers.ContainsKey("Content-Length") ? null : headers;
    }

    private static bool HasDisallowedOriginParts(Uri uri) =>
        uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0;

    private static bool IsSingletonHeader(string name) => _singletonHeaders.Contains(name);

    private static bool IsLoopbackHostName(string host) =>
        string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
        || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "::1", StringComparison.Ordinal);

    private static bool TrySplitHostPort(string value, out string host, out int? port)
    {
        host = value;
        port = null;
        if (value.StartsWith('['))
        {
            return TrySplitBracketedHost(value, out host, out port);
        }

        var colon = value.LastIndexOf(':');
        if (colon < 0)
        {
            return true;
        }

        host = value[..colon];
        return TryParsePort(value[(colon + 1)..], out port);
    }

    private static bool TrySplitBracketedHost(string value, out string host, out int? port)
    {
        host = value;
        port = null;
        var close = value.IndexOf(']', StringComparison.Ordinal);
        if (close < 0)
        {
            return false;
        }

        host = value[..(close + 1)];
        if (close + 1 == value.Length)
        {
            return true;
        }

        return value[close + 1] == ':' && TryParsePort(value[(close + 2)..], out port);
    }

    private static bool TryParsePort(string text, out int? port)
    {
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed is > 0 and <= 65535)
        {
            port = parsed;
            return true;
        }

        port = null;
        return false;
    }

    private static string StripQuery(string target)
    {
        var cut = target.IndexOfAny(['?', '#']);
        return cut < 0 ? target : target[..cut];
    }
}
