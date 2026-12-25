namespace Aw.Sindri.Features.SendReview;

// why: the forge looks for the marker and then posts, so two requests of one press that run side by side would both post
internal sealed class ReviewSendGate : IDisposable
{
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>Runs one send at a time.</summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="send">The send.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>What the send answered.</returns>
    internal async ValueTask<T> Alone<T>(Func<ValueTask<T>> send, CancellationToken cancellationToken)
    {
        await _one.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await send().ConfigureAwait(false);
        }
        finally
        {
            _ = _one.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _one.Dispose();
}
