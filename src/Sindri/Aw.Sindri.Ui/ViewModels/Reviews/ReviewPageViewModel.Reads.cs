using Aw.Kernel;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review page's reads (<see cref="ReviewPageViewModel"/>, continued): a cached answer shows at once and is read again (#6004).</summary>
internal sealed partial class ReviewPageViewModel
{
    // True while the page on screen is older than the read that is running for it.
    private bool _behind;

    /// <summary>True when the page is an old one and no read is running: Reload reads it again.</summary>
    public bool ShowsRetry { get; private set => Set(ref field, value); }

    // The repo, number and head of the diff on screen.
    private string _diffHead = string.Empty;

    private async Task Read(bool cached, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        StopRead();   // the findings watch goes on: the button stays off while a review runs
        var read = ++_reads;
        ShowsRetry = false;
        var load = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _load = load;
        try
        {
            var token = load.Token;   // why: taken once, as a newer read disposes the source
            var answer = await Fetch(url, read, cached, token).ConfigureAwait(true);
            if (read == _reads)   // else a newer read or leave happened: drop the stale answer
            {
                await Settle(answer, read, token).ConfigureAwait(true);
                ShowRetry(read);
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

    private void ShowRetry(int read)
    {
        if (read == _reads)
        {
            ShowsRetry = State == ReviewPageState.Ready && _behind;
        }
    }

    // why: an old page may show another head than GitHub would take a review or a command for (#6004)
    private void AllowSending(ReviewPage page)
    {
        var current = page.Offline is null;
        _behind = !current;
        var sendable = current && !page.Pr.Yours;
        (ApproveEnabled, RequestChangesEnabled, CommentEnabled) = (sendable, sendable, current);
        FixTarget = current ? FixTargetOf(page) : null;
        Hold(!current);
    }

    // The custom buttons and the chat are bound to the last PR shown: they send nothing until the page shows its current head.
    private void Hold(bool held) => (Actions.IsHeld, Chat.IsHeld) = (held, held);

    // The newer read of the same head keeps what the reader folded and where they were.
    private void ShowDiff(ReviewPage page, IReadOnlyDictionary<string, string>? viewed)
    {
        var head = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{page.Pr.Repo}#{page.Pr.Number}@{page.Pr.Head.Sha}");
        var place = string.Equals(head, _diffHead, StringComparison.Ordinal) ? Diff.Place() : null;
        _diffHead = head;
        Diff.Show(page.Diff, viewed);
        if (place is not null)
        {
            Diff.Restore(place);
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
        (ApproveEnabled, RequestChangesEnabled, CommentEnabled) = (false, false, false);
        FixTarget = null;
        BindSubmit(page: null);
        Hold(held: true);
    }

    // The refusals that say this PR isn't the viewer's to see any more.
    private static bool TakesThePageAway(Error error) =>
        string.Equals(error.Code, "SND-REVIEW-404", StringComparison.Ordinal)
        || string.Equals(error.Code, "SND-REVIEW-004", StringComparison.Ordinal)
        || string.Equals(error.Code, "SND-REVIEW-007", StringComparison.Ordinal);
}
