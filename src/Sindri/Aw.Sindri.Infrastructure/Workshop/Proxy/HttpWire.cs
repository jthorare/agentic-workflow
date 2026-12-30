using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal static class HttpWire
{
    internal const int MaxHeaderBytes = 65_536;
    internal const int MaxRequestBodyBytes = 16 * 1024 * 1024;
    private const int CopyBufferSize = 16_384;

    internal static async ValueTask<HttpRequestHead?> ReadRequestHeadAsync(BufferedSocketStream stream, CancellationToken cancellationToken)
    {
        var raw = await stream.ReadUntilHeaderEndAsync(MaxHeaderBytes, cancellationToken).ConfigureAwait(false);
        if (raw is null)
        {
            return null;
        }

        var lines = Encoding.ASCII.GetString(raw).Split("\r\n", StringSplitOptions.None);
        if (lines.Length == 0)
        {
            throw new InvalidDataException("Empty HTTP request line");
        }

        var parts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Malformed HTTP request line");
        }

        return new HttpRequestHead(parts[0], parts[1], parts[2], ParseHeaders(lines));
    }

    internal static async ValueTask<HttpResponseHead> ReadResponseHeadAsync(BufferedSocketStream stream, CancellationToken cancellationToken)
    {
        var raw = await stream.ReadUntilHeaderEndAsync(MaxHeaderBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("Upstream closed before sending HTTP response headers");
        var lines = Encoding.ASCII.GetString(raw).Split("\r\n", StringSplitOptions.None);
        var statusLine = lines.Length > 0 ? lines[0] : string.Empty;
        var parts = statusLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var statusCode))
        {
            throw new InvalidDataException("Malformed upstream HTTP status line");
        }

        return new HttpResponseHead(statusLine, statusCode, ParseHeaders(lines));
    }

    internal static async ValueTask<byte[]> ReadRequestBodyAsync(BufferedSocketStream stream, HttpRequestHead head, int maxBytes, CancellationToken cancellationToken)
    {
        var transfer = head.FirstHeader("Transfer-Encoding");
        if (transfer is not null && transfer.Contains("chunked", StringComparison.OrdinalIgnoreCase))
        {
            return await HttpChunkedWire.ReadBodyAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
        }

        var rawLen = head.FirstHeader("Content-Length");
        if (rawLen is null)
        {
            return [];
        }

        if (!int.TryParse(rawLen.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var length) || length < 0 || length > maxBytes)
        {
            throw new InvalidDataException("Invalid or oversized Content-Length");
        }

        return await HttpChunkedWire.ReadExactAsync(stream, length, cancellationToken).ConfigureAwait(false);
    }

    internal static async ValueTask<bool> StreamResponseBodyAsync(
        BufferedSocketStream upstream,
        NetworkStream client,
        HttpResponseHead head,
        string requestMethod,
        CancellationToken cancellationToken)
    {
        if (head.HasNoBody(requestMethod))
        {
            return true;
        }

        if (head.IsChunked())
        {
            await HttpChunkedWire.StreamAsync(upstream, client, cancellationToken).ConfigureAwait(false);
            return true;
        }

        if (head.ContentLength() is { } length)
        {
            await HttpChunkedWire.StreamFixedLengthAsync(upstream, client, length, cancellationToken).ConfigureAwait(false);
            return true;
        }

        await StreamUntilEofAsync(upstream, client, cancellationToken).ConfigureAwait(false);
        return false;
    }

    internal static async ValueTask WriteHeadersBlockAsync(
        NetworkStream target,
        string startLine,
        IReadOnlyList<KeyValuePair<string, string>> headers,
        CancellationToken cancellationToken)
    {
        var sb = new StringBuilder(512);
        _ = sb.Append(startLine).Append("\r\n");
        foreach (var header in headers)
        {
            _ = sb.Append(header.Key).Append(": ").Append(header.Value).Append("\r\n");
        }

        _ = sb.Append("\r\n");
        await target.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()), cancellationToken).ConfigureAwait(false);
    }

    internal static async ValueTask WriteSimpleResponseAsync(
        NetworkStream client,
        SimpleHttpResponse response,
        IReadOnlyList<KeyValuePair<string, string>>? extraHeaders,
        CancellationToken cancellationToken)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(response.Body);
        var headers = new List<KeyValuePair<string, string>>(6)
        {
            new("Content-Type", response.ContentType),
            new("Content-Length", bodyBytes.Length.ToString(CultureInfo.InvariantCulture)),
            new("Connection", response.CloseConnection ? "close" : "keep-alive"),
        };
        if (extraHeaders is not null)
        {
            headers.AddRange(extraHeaders);
        }

        var statusLine = string.Create(CultureInfo.InvariantCulture, $"HTTP/1.1 {response.StatusCode} {response.Reason}");
        await WriteHeadersBlockAsync(client, statusLine, headers, cancellationToken).ConfigureAwait(false);
        if (bodyBytes.Length > 0)
        {
            await client.WriteAsync(bodyBytes, cancellationToken).ConfigureAwait(false);
        }

        await client.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static List<KeyValuePair<string, string>> ParseHeaders(string[] lines)
    {
        var headers = new List<KeyValuePair<string, string>>(Math.Max(0, lines.Length - 1));
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                headers.Add(new KeyValuePair<string, string>(lines[i][..colon].Trim(), lines[i][(colon + 1)..].Trim()));
            }
        }

        return headers;
    }

    private static async ValueTask StreamUntilEofAsync(BufferedSocketStream upstream, NetworkStream client, CancellationToken cancellationToken)
    {
        var buffer = new byte[CopyBufferSize];
        while (true)
        {
            var read = await upstream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return;
            }

            await client.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            await client.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
