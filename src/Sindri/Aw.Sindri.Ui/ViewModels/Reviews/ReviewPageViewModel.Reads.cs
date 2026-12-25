using Aw.Kernel;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review page's reads (<see cref="ReviewPageViewModel"/>, continued): a cached answer shows at once and is read again (#6004).</summary>
internal sealed partial class ReviewPageViewModel
{
    // True while the page on screen is older than the read that is running for it.
    private bool _behind;

    /// <summary>True when the page is an old one and no read is running: Reload reads it again.</summary>
    public bool ShowsRetry { get; }

    private async Task Read(bool cached, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        Dispose();
        var read = ++_reads;
        var load = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _load = load;
        try
        {
            var token = load.Token;   // why: taken once, as a newer read disposes the source
            var answer = await Fetch(url, read, cached, token).ConfigureAwait(true);
            if (read == _reads)   // else a newer read or leave happened: drop the stale answer
            {
                await Settle(answer, read, token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // superseded by a newer Open/Reload or cancelled on navigation away
        }
    }

    // A cached page shows on the way, and the answer returned is then the newer read's.
    private async Task<Result<ReviewPage>> Fetch(Uri url, int read, bool cached, CancellationToken cancellationToken)
    {
        var answer = await _api.ReadReviewPage(url, _repo, _number, cached, cancellationToken).ConfigureAwait(true);
        if (!cached || answer.IsError || answer.Value.Offline is null)
        {
            return answer;
        }

        await Present(answer.Value, read, cancellationToken).ConfigureAwait(true);
        if (read != _reads)
        {
            return answer;
        }

        _behind = true;
        return await _api.ReadReviewPage(url, _repo, _number, cached: false, cancellationToken).ConfigureAwait(true);
    }

    private async Task Settle(Result<ReviewPage> answer, int read, CancellationToken cancellationToken)
    {
        if (answer.IsSuccess)
        {
            await Present(answer.Value, read, cancellationToken).ConfigureAwait(true);
        }
        else if (_behind && !TakesThePageAway(answer.Error))
        {
            MarkOld(Labels.ReviewReadAgainFailed(answer.Error.Message));
        }
        else
        {
            Fail(answer.Error);
        }
    }

    private async Task Present(ReviewPage page, int read, CancellationToken cancellationToken)
    {
        if (read != _reads)
        {
            return;
        }

        var viewed = await StoredViewed(cancellationToken).ConfigureAwait(true);
        if (read == _reads)
        {
            Show(page, viewed);
        }
    }

    private static ReviewFixTarget FixTargetOf(ReviewPage page)
    {
        var (pr, doc) = (page.Pr, page.Panels.FirstOrDefault(p => string.Equals(p.Id, "docMap", StringComparison.Ordinal))?.Data.Doc?.Id);
        return new ReviewFixTarget(pr.Repo, pr.Number, pr.Head.Sha, pr.Head.Sha7, pr.Head.Branch, pr.Author, pr.PostsFixThreads, doc ?? string.Empty);
    }

    // why: the page stays readable, but nothing that names its head can be sent until a read says the head is current
    private void MarkOld(string note)
    {
        _behind = true;
        OfflineText = note;
        (ApproveEnabled, RequestChangesEnabled) = (false, false);
        FixTarget = null;
    }

    // The refusals that say this PR isn't the viewer's to see any more.
    private static bool TakesThePageAway(Kernel.Error error) =>
        string.Equals(error.Code, "SND-REVIEW-404", StringComparison.Ordinal)
        || string.Equals(error.Code, "SND-REVIEW-004", StringComparison.Ordinal)
        || string.Equals(error.Code, "SND-REVIEW-007", StringComparison.Ordinal);
}
