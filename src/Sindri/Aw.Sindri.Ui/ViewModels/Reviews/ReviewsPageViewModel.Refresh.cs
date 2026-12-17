using Aw.Kernel;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

internal sealed partial class ReviewsPageViewModel
{
    private async Task Read(Uri url, CancellationToken cancellationToken)
    {
        var read = ++_reads;
        using var current = await ReplaceInFlight(cancellationToken).ConfigureAwait(true);
        Result<ReviewList> list;
        try
        {
            list = await _api.Reviews(url, current.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (current.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return;   // superseded by a newer refresh
        }
        finally
        {
            if (ReferenceEquals(_inFlight, current))
            {
                _inFlight = null;
            }
        }

        if (read != _reads)
        {
            return;   // a newer read was asked for since: its answer is the one to show
        }

        if (list.IsSuccess)
        {
            Show(list.Value);
            return;
        }

        Fail(list.Error);
    }

    private async Task<CancellationTokenSource> ReplaceInFlight(CancellationToken cancellationToken)
    {
        var previous = _inFlight;
        var current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _inFlight = current;
        if (previous is not null)
        {
            await previous.CancelAsync().ConfigureAwait(true);
        }

        return current;
    }
}
