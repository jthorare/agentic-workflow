using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The offer to read a repo's pull requests: GitHub is connected, and no repo is in <c language="text">context.sources.github.repos</c>.</summary>
internal sealed partial class ReviewsPageViewModel
{
    private string? _readingRepo;   // the repo added here, until GitHub was read
    private string? _readFailed;
    private bool _addingRepo;

    /// <summary>One button per repo that can be read; empty when there is nothing to offer.</summary>
    public IReadOnlyList<ReadPullsOffer> Offers { get; private set => Set(ref field, value); } = [];

    /// <summary>A repo's button was pressed: adds the repo to the ones Sindri reads, then reads the list again.</summary>
    /// <param name="offer">The repo.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>When the answer is shown.</returns>
    internal async Task PressRead(ReadPullsOffer offer, CancellationToken cancellationToken)
    {
        if (_url is not { } url || _addingRepo)
        {
            return;
        }

        _addingRepo = true;
        try
        {
            var added = await _api.ReadPulls(url, new ReadPullsSend(offer.Repo), cancellationToken).ConfigureAwait(true);
            (_readingRepo, _readFailed) = added.IsError ? (_readingRepo, Labels.ReadPullsFailed(offer.Repo, added.Error)) : (offer.Repo, null);
            _ = await Read(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _addingRepo = false;
        }
    }

    // The empty page's lines while a repo is offered or read for the first time; null when the page has its own words.
    private IReadOnlyList<string>? ShowOffers(ReviewList list, ReviewFreshnessView? github)
    {
        if (string.Equals(github?.State, "ok", StringComparison.Ordinal) || string.Equals(github?.State, "failing", StringComparison.Ordinal))
        {
            _readingRepo = null;
        }

        Offers = _readingRepo is null && list.Unread is { } unread ? [.. unread.Select(static r => new ReadPullsOffer(r))] : [];
        if (_readingRepo is { } reading)
        {
            return [Labels.ReadingPulls(reading)];
        }

        if (Offers.Count == 0)
        {
            return null;
        }

        return _readFailed is { } failed ? [Labels.ReviewsNoRepoRead, failed] : [Labels.ReviewsNoRepoRead];
    }
}
