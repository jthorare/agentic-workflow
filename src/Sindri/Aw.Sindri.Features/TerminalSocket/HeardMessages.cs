using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Aw.Sindri.Features.TerminalSocket;

/// <summary>What the client sent and is not typed yet. It never makes the reader wait, so pongs and the close are always read, and it is bounded.</summary>
internal sealed class HeardMessages
{
    private const int MostMessages = 1024;
    private const long MostChars = 4 * 1024 * 1024;
    private readonly Channel<string> _waiting = Channel.CreateUnbounded<string>();
    private long _chars;

    /// <summary>Gets how many messages wait.</summary>
    public int Count => _waiting.Reader.Count;

    /// <summary>Takes one more. False when too much waits already.</summary>
    public bool TryAdd(string message)
    {
        // one caller adds; the reader only takes away, so the room seen here can only grow
        if (Count >= MostMessages || Interlocked.Read(ref _chars) + message.Length > MostChars)
        {
            return false;
        }

        _ = Interlocked.Add(ref _chars, message.Length);   // before the write: the reader may take it away at once
        if (_waiting.Writer.TryWrite(message))
        {
            return true;
        }

        _ = Interlocked.Add(ref _chars, -message.Length);
        return false;
    }

    /// <summary>The client sends no more.</summary>
    public void Complete() => _ = _waiting.Writer.TryComplete();

    /// <summary>The messages in order, until the client sends no more.</summary>
    public async IAsyncEnumerable<string> ReadAll([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var message in _waiting.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            _ = Interlocked.Add(ref _chars, -message.Length);
            yield return message;
        }
    }
}
