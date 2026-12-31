using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Sindri's own reviews on the board (<see cref="BoardHubViewModel"/>, continued; issue 7055): what each card's newest review found, and the page a press on "Review" asks for.</summary>
internal sealed partial class BoardHubViewModel
{
    // why: a run's row doesn't name its pull request, so each run is read once per status and kept
    private const int ReviewRunsLookedAt = 30;

    private Dictionary<string, (string Status, BoardReview? Review)> _reviewRuns = new(StringComparer.Ordinal);
    private Dictionary<string, BoardReview> _reviews = new(StringComparer.OrdinalIgnoreCase);
    private bool _readingReviews;
    private bool _readReviewsAgain;

    /// <summary>"Review" was pressed on a card.</summary>
    internal event EventHandler<BoardReviewRequestedEventArgs>? ReviewRequested;

    /// <summary>The newest commit of a pull request ('owner/name#42') as the Reviews list knows it, or null.</summary>
    internal Func<string, string?> HeadOf { get; set; } = static _ => null;

    private void LoadReviews(Uri url)
    {
        ShowReviews();   // a card drawn just now gets what is known
        if (_readingReviews)
        {
            _readReviewsAgain = true;
        }
        else if (_cards.Values.Any(static c => c.ShowsReview))
        {
            _ = ReadReviews(url);
        }
    }

    private async Task ReadReviews(Uri url)
    {
        _readingReviews = true;
        try
        {
            do
            {
                _readReviewsAgain = false;
                await ReadReviewsOnce(url).ConfigureAwait(true);
            }
            while (_readReviewsAgain && IsActive);
        }
        finally
        {
            _readingReviews = false;
        }
    }

    private async Task ReadReviewsOnce(Uri url)
    {
        var (found, _) = await ReviewWorkflow.Find(name => _api.Workflow(url, name, CancellationToken.None)).ConfigureAwait(true);
        var slug = found ?? ReviewWorkflow.Template;
        var going = await _api.WorkflowRunsGoing(url, slug, CancellationToken.None).ConfigureAwait(true);
        var newest = await _api.WorkflowRuns(url, slug, CancellationToken.None).ConfigureAwait(true);
        if (going.IsError || newest.IsError)
        {
            return;   // what is known stays
        }

        // why: as on the review page, a run that isn't over wins, however many ended ones are newer
        var (runs, reviews) = (new Dictionary<string, (string Status, BoardReview? Review)>(StringComparer.Ordinal), new Dictionary<string, BoardReview>(StringComparer.OrdinalIgnoreCase));
        foreach (var row in going.Value.Runs.Concat(newest.Value.Runs).DistinctBy(static r => r.Id, StringComparer.Ordinal).Take(ReviewRunsLookedAt))
        {
            if (await ReviewOf(url, row).ConfigureAwait(true) is not { } known)
            {
                continue;
            }

            runs[row.Id] = known;
            if (known.Review is { } review)
            {
                _ = reviews.TryAdd(review.Pull, review);
            }
        }

        (_reviewRuns, _reviews) = (runs, reviews);
        ShowReviews();
    }

    private async Task<(string Status, BoardReview? Review)?> ReviewOf(Uri url, WorkflowRunRowView row)
    {
        if (_reviewRuns.TryGetValue(row.Id, out var kept) && string.Equals(kept.Status, row.Status, StringComparison.Ordinal))
        {
            return kept;
        }

        var run = await _api.WorkflowRun(url, row.Id, CancellationToken.None).ConfigureAwait(true);
        return run.IsError ? null : (run.Value.Status, BoardReview.Of(run.Value));
    }

    private void ShowReviews()
    {
        foreach (var card in _cards.Values)
        {
            card.ShowReview(_reviews.TryGetValue(card.PullReference, out var review) ? review.Words(HeadOf(card.PullReference)) : string.Empty);
        }
    }

    // The card's pull requests, the main one first. A replaced one is still linked. A read that fails leaves the main one.
    private async Task<IReadOnlyList<string>> PullsOf(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        string[] main = [card.PullReference];
        if (card.CardKind != 0 || _url is not { } url)
        {
            return main;
        }

        var read = await _api.GetCardReplies(url, card.Id, cancellationToken).ConfigureAwait(true);
        var linked = read.IsError ? [] : (read.Value.Links ?? []).Where(static l => string.Equals(l.Kind, "pr", StringComparison.Ordinal)).Select(static l => l.Reference);
        return [.. main.Concat(linked).Where(static p => BoardPull.Read(p) is not null).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    // why: the links are read first, and by then the person may be on another page
    private void RequestReview(BoardCardViewModel card, string pull)
    {
        if (IsActive && BoardPull.Read(pull) is var (repo, number))
        {
            ReviewRequested?.Invoke(this, new BoardReviewRequestedEventArgs(card, repo, number));
        }
    }
}
