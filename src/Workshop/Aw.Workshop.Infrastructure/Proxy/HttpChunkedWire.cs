using System.Buffers;
using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace Aw.Workshop.Infrastructure.Proxy;

internal static class HttpChunkedWire
{
    private const int MaxChunkLineBytes = 1024;
    private const int MaxTrailerLines = 256;
    private const int CopyBufferSize = 16_384;
    private static readonly byte[] _lineEnd = "\r\n"u8.ToArray();

    internal static async ValueTask<byte[]> ReadBodyAsync(BufferedSocketStream stream, int maxBytes, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        while (true)
        {
            var sizeLine = await stream.ReadLineAsync(MaxChunkLineBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("Unexpected EOF reading chunk size");
            var size = ParseChunkSize(sizeLine);
            if (size == 0)
            {
                await DrainTrailersAsync(stream, cancellationToken).ConfigureAwait(false);
                return output.ToArray();
            }

            if (output.Length + size > maxBytes)
            {
                throw new InvalidDataException("Chunked request body exceeds maximum size");
            }

            var chunk = await ReadExactAsync(stream, size, cancellationToken).ConfigureAwait(false);
            await output.WriteAsync(chunk, cancellationToken).ConfigureAwait(false);
            await RequireChunkTerminatorAsync(stream, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async ValueTask StreamAsync(BufferedSocketStream upstream, NetworkStream client, CancellationToken cancellationToken)
    {
        while (true)
        {
            var sizeLine = await upstream.ReadLineAsync(MaxChunkLineBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("Unexpected EOF in upstream chunked response");
            var size = ParseChunkSize(sizeLine);
            await client.WriteAsync(Encoding.ASCII.GetBytes(sizeLine + "\r\n"), cancellationToken).ConfigureAwait(false);
            if (size == 0)
            {
                await ForwardTrailersAsync(upstream, client, cancellationToken).ConfigureAwait(false);
                await client.FlushAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            await StreamFixedLengthAsync(upstream, client, size, cancellationToken).ConfigureAwait(false);
            await RequireChunkTerminatorAsync(upstream, cancellationToken).ConfigureAwait(false);
            await client.WriteAsync(_lineEnd, cancellationToken).ConfigureAwait(false);
            await client.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async ValueTask<byte[]> ReadExactAsync(BufferedSocketStream stream, int length, CancellationToken cancellationToken)
    {
        var result = new byte[length];
        var offset = 0;
        while (offset < length)
        {
            var read = await stream.ReadAsync(result.AsMemory(offset, length - offset), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new InvalidDataException("Unexpected EOF while reading HTTP body");
            }

            offset += read;
        }

        return result;
    }

    internal static async ValueTask StreamFixedLengthAsync(BufferedSocketStream upstream, NetworkStream client, long length, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            var remaining = length;
            while (remaining > 0)
            {
                var want = (int)Math.Min(buffer.Length, remaining);
                var read = await upstream.ReadAsync(buffer.AsMemory(0, want), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new InvalidDataException("Unexpected EOF streaming upstream body");
                }

                await client.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                await client.FlushAsync(cancellationToken).ConfigureAwait(false);
                remaining -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static int ParseChunkSize(string line)
    {
        if (HttpHeaderValidation.ContainsControlOrLineBreak(line))
        {
            throw new InvalidDataException("Control character in HTTP chunk size line");
        }

        var semi = line.IndexOf(';', StringComparison.Ordinal);
        var token = (semi >= 0 ? line[..semi] : line).Trim(' ', '\t');
        return token.Length == 0 || !int.TryParse(token, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var size) || size < 0
            ? throw new InvalidDataException("Malformed HTTP chunk size")
            : size;
    }

    private static async ValueTask RequireChunkTerminatorAsync(BufferedSocketStream stream, CancellationToken cancellationToken)
    {
        var line = await stream.ReadLineAsync(MaxChunkLineBytes, cancellationToken).ConfigureAwait(false);
        if (line is null || line.Length != 0)
        {
            throw new InvalidDataException("Expected CRLF after HTTP chunk payload");
        }
    }

    private static async ValueTask DrainTrailersAsync(BufferedSocketStream stream, CancellationToken cancellationToken)
    {
        var totalBytes = 0;
        var lines = 0;
        while (true)
        {
            var trailer = await stream.ReadLineAsync(MaxChunkLineBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("Unexpected EOF in HTTP chunked trailers");
            if (trailer.Length == 0)
            {
                return;
            }

            totalBytes += trailer.Length + 2;
            lines++;
            if (totalBytes > HttpWire.MaxHeaderBytes || lines > MaxTrailerLines || HttpHeaderValidation.ContainsControlOrLineBreak(trailer))
            {
                throw new InvalidDataException("HTTP chunked trailers exceed limit or contain invalid characters");
            }
        }
    }

    private static async ValueTask ForwardTrailersAsync(BufferedSocketStream upstream, NetworkStream client, CancellationToken cancellationToken)
    {
        var totalBytes = 0;
        var lines = 0;
        while (true)
        {
            var trailer = await upstream.ReadLineAsync(MaxChunkLineBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("Unexpected EOF in upstream chunked trailers");
            if (trailer.Length == 0)
            {
                await client.WriteAsync(_lineEnd, cancellationToken).ConfigureAwait(false);
                return;
            }

            totalBytes += trailer.Length + 2;
            lines++;
            if (totalBytes > HttpWire.MaxHeaderBytes || lines > MaxTrailerLines || HttpHeaderValidation.ContainsControlOrLineBreak(trailer))
            {
                throw new InvalidDataException("Upstream chunked trailers exceed limit or contain invalid characters");
            }

            await client.WriteAsync(Encoding.ASCII.GetBytes(trailer + "\r\n"), cancellationToken).ConfigureAwait(false);
        }
    }
}
