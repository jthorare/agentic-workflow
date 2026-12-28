namespace Aw.Context.Infrastructure.Git;

/// <summary>Hands the replies of one 'git cat-file --batch' over one at a time, until <see cref="End"/>.</summary>
/// <param name="count">How many blobs were asked for.</param>
/// <param name="maxChars">The most characters of a blob to hand over.</param>
/// <param name="take">Gets each blob's place and its text, null when git has no such blob.</param>
internal sealed class BlobHandover(int count, int maxChars, Action<int, string?> take)
{
    private readonly Lock _gate = new();
    private bool _ended;

    /// <summary>Reads git's stdout and hands over each blob before it reads the next.</summary>
    /// <param name="stdout">What git writes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether every blob was handed over.</returns>
    internal async Task<bool> Read(StreamReader stdout, CancellationToken cancellationToken)
    {
        var replies = new BlobReplies(stdout.BaseStream, maxChars);
        try
        {
            for (var i = 0; i < count; i++)
            {
                if (!Give(i, await replies.Next(cancellationToken).ConfigureAwait(false)))
                {
                    return false;
                }
            }

            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
        finally
        {
            stdout.Dispose();   // why: after an early end git would wait for a reader until its time is up
        }
    }

    /// <summary>Stops the handover: waits for a blob being taken, and no other follows. A cancelled git call returns before the task that reads its stdout does.</summary>
    internal void End()
    {
        lock (_gate)
        {
            _ended = true;
        }
    }

    private bool Give(int index, string? text)
    {
        lock (_gate)
        {
            if (!_ended)
            {
                take(index, text);
            }

            return !_ended;
        }
    }
}
