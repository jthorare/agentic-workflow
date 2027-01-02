using System.Buffers;
using System.Net.Sockets;
using System.Text;

namespace Aw.Workshop.Infrastructure.Proxy;

internal sealed class BufferedSocketStream(NetworkStream inner) : IDisposable
{
    private static readonly byte[] _headerEnd = "\r\n\r\n"u8.ToArray();
    private static readonly byte[] _lineEnd = "\r\n"u8.ToArray();
    private byte[] _buffer = ArrayPool<byte>.Shared.Rent(16_384);
    private int _offset;
    private int _count;

    internal NetworkStream Inner { get; } = inner;

    internal ReadOnlyMemory<byte> BufferedRemaining => _buffer.AsMemory(_offset, _count);

    /// <summary>Returns the read buffer to the pool. The owner of the socket closes <see cref="Inner"/>.</summary>
    public void Dispose()
    {
        var rented = _buffer;
        _buffer = [];
        ConsumeBuffered();
        if (rented.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    internal void ConsumeBuffered()
    {
        _offset = 0;
        _count = 0;
    }

    internal async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken)
    {
        if (_count > 0)
        {
            var copy = Math.Min(_count, destination.Length);
            _buffer.AsMemory(_offset, copy).CopyTo(destination);
            _offset += copy;
            _count -= copy;
            if (_count == 0)
            {
                _offset = 0;
            }

            return copy;
        }

        return await Inner.ReadAsync(destination, cancellationToken).ConfigureAwait(false);
    }

    internal async ValueTask<byte[]?> ReadUntilHeaderEndAsync(int maxBytes, CancellationToken cancellationToken) =>
        await ReadUntilDelimiterAsync(_headerEnd, maxBytes, cancellationToken).ConfigureAwait(false);

    internal async ValueTask<string?> ReadLineAsync(int maxBytes, CancellationToken cancellationToken)
    {
        var bytes = await ReadUntilDelimiterAsync(_lineEnd, maxBytes, cancellationToken).ConfigureAwait(false);
        return bytes is null ? null : Encoding.ASCII.GetString(bytes);
    }

    private async ValueTask<byte[]?> ReadUntilDelimiterAsync(byte[] delimiter, int maxBytes, CancellationToken cancellationToken)
    {
        while (true)
        {
            var found = _buffer.AsSpan(_offset, _count).IndexOf(delimiter);
            if (found > maxBytes)
            {
                throw new InvalidDataException("HTTP frame exceeds maximum allowed size");
            }

            if (found >= 0)
            {
                var result = _buffer.AsSpan(_offset, found).ToArray();
                var advance = found + delimiter.Length;
                _offset += advance;
                _count -= advance;
                if (_count == 0)
                {
                    _offset = 0;
                }

                return result;
            }

            if (_count >= maxBytes)
            {
                throw new InvalidDataException("HTTP frame exceeds maximum allowed size");
            }

            if (!await FillAsync(maxBytes, cancellationToken).ConfigureAwait(false))
            {
                return _count == 0 ? null : throw new InvalidDataException("Unexpected EOF while reading HTTP frame");
            }
        }
    }

    private async ValueTask<bool> FillAsync(int maxBytes, CancellationToken cancellationToken)
    {
        CompactOrGrow(maxBytes);
        var read = await Inner.ReadAsync(_buffer.AsMemory(_offset + _count, _buffer.Length - (_offset + _count)), cancellationToken).ConfigureAwait(false);
        _count += read;
        return read > 0;
    }

    private void CompactOrGrow(int maxBytes)
    {
        if (_offset > 0)
        {
            _buffer.AsSpan(_offset, _count).CopyTo(_buffer);
            _offset = 0;
        }

        if (_count == _buffer.Length)
        {
            var next = Math.Min(_buffer.Length * 2, maxBytes + 4096);
            var larger = ArrayPool<byte>.Shared.Rent(next);
            _buffer.AsSpan(0, _count).CopyTo(larger);
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = larger;
        }
    }
}
