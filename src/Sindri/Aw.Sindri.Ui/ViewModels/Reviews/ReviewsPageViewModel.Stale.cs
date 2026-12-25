using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's error lines (continued): the code each keeps for a tooltip, apart from its words.</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>The stale line's error code, for its tooltip; null for none.</summary>
    public string? StaleDetail { get; private set => Set(ref field, value); }

    /// <summary>Each distinct reason a row of the queue shown has no CI or required checks, once above the list.</summary>
    public IReadOnlyList<string> NotReadReasons
    {
        get;
        private set
        {
            if (field.SequenceEqual(value, StringComparer.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasNotReadReasons));
        }
    } = [];

    /// <summary>True when at least one unread row names why its summary wasn't read.</summary>
    public bool HasNotReadReasons => NotReadReasons.Count > 0;

    // An empty cache only proves there are no PRs after a successful GitHub read.
    private void ShowReadState(ReviewList list, int groupCount)
    {
        var github = list.Freshness.FirstOrDefault(f => string.Equals(f.Source, "github", StringComparison.Ordinal));
        var stale = list.Stale;
        var text = stale is null ? null : ServedTime.Local(stale.Text, "PR list is from ", github?.At, _clock.LocalTimeZone);
        StaleText = text is not null && groupCount > 0 ? Labels.ReviewsStaleRows(text) : text;
        StaleDetail = stale?.Code;
        ShowHeader(list, groupCount, stale is null ? github : null);
        var verified = stale is null && string.Equals(github?.State, "ok", StringComparison.Ordinal);
        EmptyLines = groupCount == 0 ? EmptyMessage(list, github, verified) : null;
    }

    private IReadOnlyList<string>? EmptyMessage(ReviewList list, ReviewFreshnessView? github, bool verified)
    {
        if (list.Empty is not { } empty)
        {
            return null;
        }

        return ShowOffers(list, github) ?? (verified ? [empty.Text, empty.Hint, empty.Teams] : [Labels.ReviewsUnverified]);
    }

    /// <summary>The last read's failure line; empty when the last read worked.</summary>
    public string Error { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The failed read's code and the served detail, for the error line's tooltip; null when the last read worked.</summary>
    public string? ErrorDetail { get; private set => Set(ref field, value); }
}
