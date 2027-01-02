using System.Buffers;
using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace Aw.Workshop.Infrastructure.Proxy;

internal static class HttpWire
{
    internal const int MaxHeaderBytes = 65_536;
    internal const int MaxRequestBodyBytes = 16 * 1024 * 1024;
    private const int CopyBufferSize = 16_384;
    private static readonly byte[] _continue = "HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray();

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

        var (method, target, version) = HttpHeaderValidation.ParseRequestLine(lines[0]);
        return new HttpRequestHead(method, target, version, HttpHeaderValidation.ParseHeaders(lines));
    }

    internal static async ValueTask<HttpResponseHead> ReadResponseHeadAsync(BufferedSocketStream stream, CancellationToken cancellationToken)
    {
        var raw = await stream.ReadUntilHeaderEndAsync(MaxHeaderBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("Upstream closed before sending HTTP response headers");
        var lines = Encoding.ASCII.GetString(raw).Split("\r\n", StringSplitOptions.None);
        var statusLine = lines.Length > 0 ? lines[0] : string.Empty;
        if (HttpHeaderValidation.ContainsControlOrLineBreak(statusLine))
        {
            throw new InvalidDataException("Control character in upstream HTTP status line");
        }

        var parts = statusLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var statusCode))
        {
            throw new InvalidDataException("Malformed upstream HTTP status line");
        }

        return new HttpResponseHead(statusLine, statusCode, HttpHeaderValidation.ParseHeaders(lines));
    }

    /// <summary>Answers an Expect header here, because the proxy reads the whole body before it contacts the app.</summary>
    internal static async ValueTask AllowExpectedBodyAsync(NetworkStream client, HttpRequestHead head, CancellationToken cancellationToken)
    {
        if (head.ExpectsContinue())
        {
            await client.WriteAsync(_continue, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async ValueTask<byte[]> ReadRequestBodyAsync(BufferedSocketStream stream, HttpRequestHead head, int maxBytes, CancellationToken cancellationToken)
    {
        var transferValues = head.HeaderValues("Transfer-Encoding").ToList();
        var contentLengthValues = head.HeaderValues("Content-Length").ToList();
        if (transferValues.Count > 0 && contentLengthValues.Count > 0)
        {
            throw new InvalidDataException("Conflicting Transfer-Encoding and Content-Length headers");
        }

        if (transferValues.Count > 0)
        {
            ValidateChunkedTransferEncoding(transferValues);
            return await HttpChunkedWire.ReadBodyAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
        }

        if (contentLengthValues.Count == 0)
        {
            return [];
        }

        var length = ParseValidatedContentLength(contentLengthValues, maxBytes);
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

    private static void ValidateChunkedTransferEncoding(List<string> values)
    {
        var codings = new List<string>();
        foreach (var header in values)
        {
            foreach (var part in header.Split(','))
            {
                var trimmed = part.Trim(' ', '\t');
                if (trimmed.Length == 0)
                {
                    throw new InvalidDataException("Empty coding in Transfer-Encoding header");
                }

                codings.Add(trimmed);
            }
        }

        if (codings.Count != 1 || !string.Equals(codings[0], "chunked", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Unsupported Transfer-Encoding header");
        }
    }

    private static int ParseValidatedContentLength(List<string> values, int maxBytes)
    {
        if (values.Count != 1)
        {
            throw new InvalidDataException("Multiple Content-Length headers are not permitted");
        }

        var raw = values[0];
        if (!long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var length) || length > maxBytes)
        {
            throw new InvalidDataException("Invalid or oversized Content-Length header");
        }

        return (int)length;
    }

    private static async ValueTask StreamUntilEofAsync(BufferedSocketStream upstream, NetworkStream client, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            int read;
            while ((read = await upstream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await client.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                await client.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
