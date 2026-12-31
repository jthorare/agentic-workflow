using Aw.Kernel;
using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

internal sealed partial class ReviewsPageViewModel
{
    /// <summary>Updates the API's base URL without starting a read (so Retry, Save and OpenLibrary never stay pinned to a dead port).</summary>
    /// <param name="url">The API's base URL.</param>
    internal void SetUrl(Uri url) => _url = url;

    /// <summary>Reads the list and reports whether the read succeeded and was shown (false when failed or superseded).</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the answer succeeded and was shown.</returns>
    internal Task<bool> TryRefresh(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        return Read(url, cancellationToken);
    }

    private async Task<bool> Read(Uri url, CancellationToken cancellationToken)
    {
        var read = ++_reads;
        if (Interlocked.Exchange(ref _cancelInFlight, value: null) is { } previous)
        {
            await previous().ConfigureAwait(true);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (read != _reads)
        {
            return false;   // a newer read arrived while waiting for the older one to cancel
        }

        var current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var cancel = Canceller(current);
        _cancelInFlight = cancel;
        Result<ReviewList> list;
        try
        {
            list = await _api.Reviews(url, current.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (current.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;   // superseded by a newer refresh
        }
        finally
        {
            _ = Interlocked.CompareExchange(ref _cancelInFlight, value: null, comparand: cancel);
            current.Dispose();
        }

        return ApplyRead(read, list);
    }

    private bool ApplyRead(int read, Result<ReviewList> list)
    {
        if (read != _reads)
        {
            return false;   // a newer read was asked for since: its answer is the one to show
        }

        if (list.IsSuccess)
        {
            Show(list.Value);
            WaitForCi(list.Value);
            return true;
        }

        Fail(list.Error);
        return false;
    }

    private static Func<Task> Canceller(CancellationTokenSource source) => () => CancelQuietly(source);

    private static async Task CancelQuietly(CancellationTokenSource source)
    {
        try
        {
            await source.CancelAsync().ConfigureAwait(true);
        }
        catch (ObjectDisposedException)
        {
            // the superseded read already completed and disposed its token source
        }
    }
}
