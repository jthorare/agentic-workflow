using System.Globalization;
using System.Net.Sockets;
using System.Text;
using Aw.UiDriver.Core.Protocol;

namespace Aw.UiDriver.Avalonia;

/// <summary>Minimal loopback HTTP/1.1 framing for <see cref="DriverServer"/> over a direct <see cref="TcpListener"/> socket.</summary>
internal static class LoopbackHttp
{
    internal const int MaxHeaderBytes = 64 * 1024;
    internal const int MaxBodyBytes = 4 * 1024 * 1024;

    private static readonly byte[] _continueResponse = "HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray();

    private static readonly HashSet<string> _singletonHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Content-Length",
        "Transfer-Encoding",
        DriverEndpoint.TokenHeader,
    };

    internal static async Task<LoopbackRequest?> ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        using var leftover = new MemoryStream();
        var headerBytes = await ReadHeaderBlockAsync(stream, leftover, cancellationToken).ConfigureAwait(false);
        if (headerBytes is null)
        {
            return null;
        }

        var (method, path, headers) = ParseHead(headerBytes);
        var body = await ReadBodyAsync(stream, leftover, headers, cancellationToken).ConfigureAwait(false);
        return new LoopbackRequest(method, path, headers, body);
    }

    internal static async Task WriteResponseAsync(NetworkStream stream, Reply reply, CancellationToken cancellationToken)
    {
        var head = string.Create(
            CultureInfo.InvariantCulture,
            $"HTTP/1.1 {reply.Status} {ReasonPhrase(reply.Status)}\r\nContent-Type: {reply.ContentType}\r\nContent-Length: {reply.Body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
        if (!reply.Body.IsEmpty)
        {
            await stream.WriteAsync(reply.Body, cancellationToken).ConfigureAwait(false);
        }

        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]?> ReadHeaderBlockAsync(NetworkStream stream, MemoryStream leftover, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var accumulated = new MemoryStream();
        while (accumulated.Length <= MaxHeaderBytes)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return accumulated.Length == 0 ? null : throw new InvalidDataException("unexpected EOF in HTTP headers");
            }

            accumulated.Write(buffer.AsSpan(0, read));
            var span = accumulated.GetBuffer().AsSpan(0, (int)accumulated.Length);
            var end = span.IndexOf("\r\n\r\n"u8);
            if (end >= 0)
            {
                var tail = span[(end + 4)..];
                if (!tail.IsEmpty)
                {
                    leftover.Write(tail);
                    leftover.Position = 0;
                }

                return span[..end].ToArray();
            }
        }

        throw new InvalidDataException("HTTP headers exceed size limit");
    }

    private static (string Method, string Path, Dictionary<string, string> Headers) ParseHead(byte[] headerBytes)
    {
        var lines = Encoding.ASCII.GetString(headerBytes).Split("\r\n", StringSplitOptions.None);
        if (lines.Length == 0)
        {
            throw new InvalidDataException("empty HTTP request");
        }

        var parts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
        {
            throw new InvalidDataException("malformed HTTP request line");
        }

        var path = ExtractPath(parts[1]);
        var headers = ParseHeaders(lines.AsSpan(1));
        return (parts[0], path, headers);
    }

    private static string ExtractPath(string target)
    {
        if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return Uri.TryCreate(target, UriKind.Absolute, out var uri)
                ? uri.AbsolutePath
                : throw new InvalidDataException("malformed HTTP request target");
        }

        if (!target.StartsWith('/'))
        {
            throw new InvalidDataException("malformed HTTP request target");
        }

        var cut = target.IndexOfAny(['?', '#']);
        return cut < 0 ? target : target[..cut];
    }

    private static Dictionary<string, string> ParseHeaders(ReadOnlySpan<string> lines)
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
                throw new InvalidDataException("malformed HTTP header");
            }

            var name = line[..colon].Trim();
            if (name.Length == 0 || (headers.ContainsKey(name) && _singletonHeaders.Contains(name)))
            {
                throw new InvalidDataException("duplicate or empty HTTP header");
            }

            headers[name] = line[(colon + 1)..].Trim();
        }

        if (headers.ContainsKey("Transfer-Encoding") && headers.ContainsKey("Content-Length"))
        {
            throw new InvalidDataException("conflicting Transfer-Encoding and Content-Length headers");
        }

        return headers;
    }

    private static async Task<byte[]> ReadBodyAsync(
        NetworkStream stream,
        MemoryStream leftover,
        Dictionary<string, string> headers,
        CancellationToken cancellationToken)
    {
        var hasChunked = headers.TryGetValue("Transfer-Encoding", out var transferEncoding);
        var hasLength = headers.TryGetValue("Content-Length", out var rawLength);
        if (!hasChunked && !hasLength)
        {
            return [];
        }

        if (headers.TryGetValue("Expect", out var expect) && expect.Contains("100-continue", StringComparison.OrdinalIgnoreCase))
        {
            await stream.WriteAsync(_continueResponse, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        if (hasChunked)
        {
            if (!string.Equals(transferEncoding, "chunked", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("unsupported Transfer-Encoding");
            }

            return await ReadChunkedAsync(stream, leftover, cancellationToken).ConfigureAwait(false);
        }

        if (!long.TryParse(rawLength, NumberStyles.None, CultureInfo.InvariantCulture, out var length) || length > MaxBodyBytes)
        {
            throw new InvalidDataException("invalid or oversized Content-Length");
        }

        return length == 0 ? [] : await ReadExactAsync(stream, leftover, (int)length, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadChunkedAsync(NetworkStream stream, MemoryStream leftover, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        while (true)
        {
            var line = await ReadAsciiLineAsync(stream, leftover, cancellationToken).ConfigureAwait(false);
            if (!TryParseChunkSize(line, out var chunkSize))
            {
                throw new InvalidDataException("malformed chunked transfer encoding");
            }

            if (chunkSize == 0)
            {
                await ConsumeTrailersAsync(stream, leftover, cancellationToken).ConfigureAwait(false);
                return output.ToArray();
            }

            if (output.Length + chunkSize > MaxBodyBytes)
            {
                throw new InvalidDataException("chunked body exceeds size limit");
            }

            var chunk = await ReadExactAsync(stream, leftover, chunkSize + 2, cancellationToken).ConfigureAwait(false);
            if (chunk[chunkSize] != (byte)'\r' || chunk[chunkSize + 1] != (byte)'\n')
            {
                throw new InvalidDataException("malformed chunk terminator");
            }

            output.Write(chunk.AsSpan(0, chunkSize));
        }
    }

    private static async Task ConsumeTrailersAsync(NetworkStream stream, MemoryStream leftover, CancellationToken cancellationToken)
    {
        while (true)
        {
            var trailer = await ReadAsciiLineAsync(stream, leftover, cancellationToken).ConfigureAwait(false);
            if (trailer.Length == 0)
            {
                return;
            }
        }
    }

    private static bool TryParseChunkSize(string line, out int chunkSize)
    {
        var semi = line.IndexOf(';', StringComparison.Ordinal);
        var text = (semi < 0 ? line : line[..semi]).Trim();
        return int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out chunkSize) && chunkSize >= 0;
    }

    private static async Task<string> ReadAsciiLineAsync(NetworkStream stream, MemoryStream leftover, CancellationToken cancellationToken)
    {
        using var line = new MemoryStream();
        var one = new byte[1];
        while (line.Length < 1024)
        {
            var read = leftover.Read(one);
            if (read == 0)
            {
                read = await stream.ReadAsync(one, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new InvalidDataException("unexpected EOF in chunked body");
                }
            }

            if (one[0] == (byte)'\n')
            {
                var bytes = line.ToArray();
                var len = bytes.Length > 0 && bytes[^1] == (byte)'\r' ? bytes.Length - 1 : bytes.Length;
                return Encoding.ASCII.GetString(bytes, 0, len);
            }

            line.WriteByte(one[0]);
        }

        throw new InvalidDataException("HTTP chunk line exceeds limit");
    }

    private static async Task<byte[]> ReadExactAsync(NetworkStream stream, MemoryStream leftover, int count, CancellationToken cancellationToken)
    {
        var buffer = new byte[count];
        var filled = leftover.Read(buffer.AsSpan(0, count));
        while (filled < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(filled, count - filled), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new InvalidDataException("unexpected EOF in HTTP body");
            }

            filled += read;
        }

        return buffer;
    }

    private static string ReasonPhrase(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        401 => "Unauthorized",
        404 => "Not Found",
        408 => "Request Timeout",
        413 => "Payload Too Large",
        _ => "Internal Server Error",
    };
}
