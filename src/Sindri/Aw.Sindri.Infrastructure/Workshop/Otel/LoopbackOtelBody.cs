using System.Globalization;
using System.IO.Compression;
using System.Net.Sockets;
using System.Text;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Reads bounded Content-Length, chunked, and gzip-encoded HTTP/1.1 bodies for the OTLP receiver.</summary>
internal static class LoopbackOtelBody
{
    internal const int MaxBodyBytes = 4 * 1024 * 1024;

    private static readonly byte[] _continueResponse = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");

    internal static async ValueTask<(int StatusCode, byte[]? Body)> ReadAsync(
        NetworkStream stream,
        MemoryStream leftover,
        IReadOnlyDictionary<string, string> headers,
        CancellationToken cancellationToken)
    {
        if (headers.TryGetValue("Expect", out var expect) && expect.Contains("100-continue", StringComparison.OrdinalIgnoreCase))
        {
            await stream.WriteAsync(_continueResponse, cancellationToken).ConfigureAwait(false);
        }

        var (status, raw) = headers.TryGetValue("Transfer-Encoding", out var encoding) && encoding.Contains("chunked", StringComparison.OrdinalIgnoreCase)
            ? await ReadChunkedAsync(stream, leftover, cancellationToken).ConfigureAwait(false)
            : await ReadContentLengthAsync(stream, leftover, headers, cancellationToken).ConfigureAwait(false);

        if (status != 200 || raw is null)
        {
            return (status, null);
        }

        return headers.TryGetValue("Content-Encoding", out var contentEncoding)
            && contentEncoding.Contains("gzip", StringComparison.OrdinalIgnoreCase)
            ? DecompressGzip(raw)
            : (200, raw);
    }

    private static async ValueTask<(int StatusCode, byte[]? Body)> ReadContentLengthAsync(
        NetworkStream stream,
        MemoryStream leftover,
        IReadOnlyDictionary<string, string> headers,
        CancellationToken cancellationToken)
    {
        if (!headers.TryGetValue("Content-Length", out var rawLength)
            || !int.TryParse(rawLength, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            return (400, null);
        }

        if (length > MaxBodyBytes)
        {
            return (413, null);
        }

        var body = await ReadExactAsync(stream, leftover, length, cancellationToken).ConfigureAwait(false);
        return body is null ? (400, null) : (200, body);
    }

    private static async ValueTask<(int StatusCode, byte[]? Body)> ReadChunkedAsync(
        NetworkStream stream,
        MemoryStream leftover,
        CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        while (true)
        {
            var line = await ReadAsciiLineAsync(stream, leftover, cancellationToken).ConfigureAwait(false);
            if (!TryParseChunkSize(line, out var chunkSize))
            {
                return (400, null);
            }

            if (chunkSize == 0)
            {
                return (200, output.ToArray());
            }

            if (output.Length + chunkSize > MaxBodyBytes)
            {
                return (413, null);
            }

            var chunk = await ReadExactAsync(stream, leftover, chunkSize + 2, cancellationToken).ConfigureAwait(false);
            if (chunk is null || chunk[chunkSize] != (byte)'\r' || chunk[chunkSize + 1] != (byte)'\n')
            {
                return (400, null);
            }

            output.Write(chunk.AsSpan(0, chunkSize));
        }
    }

    private static bool TryParseChunkSize(string? line, out int chunkSize)
    {
        chunkSize = 0;
        if (line is null)
        {
            return false;
        }

        var semi = line.IndexOf(';', StringComparison.Ordinal);
        var sizeText = (semi < 0 ? line : line[..semi]).Trim();
        return int.TryParse(sizeText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out chunkSize) && chunkSize >= 0;
    }

    private static async ValueTask<string?> ReadAsciiLineAsync(NetworkStream stream, MemoryStream leftover, CancellationToken cancellationToken)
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
                    return null;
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

        return null;
    }

    private static async ValueTask<byte[]?> ReadExactAsync(NetworkStream stream, MemoryStream leftover, int count, CancellationToken cancellationToken)
    {
        var buffer = new byte[count];
        var filled = leftover.Read(buffer.AsSpan(0, count));
        while (filled < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(filled, count - filled), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return null;
            }

            filled += read;
        }

        return buffer;
    }

    private static (int StatusCode, byte[]? Body) DecompressGzip(byte[] compressed)
    {
        try
        {
            using var input = new MemoryStream(compressed);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var chunk = new byte[8192];
            while (true)
            {
                var read = gzip.Read(chunk);
                if (read == 0)
                {
                    return (200, output.ToArray());
                }

                if (output.Length + read > MaxBodyBytes)
                {
                    return (413, null);
                }

                output.Write(chunk.AsSpan(0, read));
            }
        }
        catch (InvalidDataException)
        {
            return (400, null);
        }
    }
}
