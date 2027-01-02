namespace Aw.Sindri.Ui.Platform;

internal sealed partial record UiPreferences
{
    /// <summary>The agents that ended together and that the person said "Not now" to, by their time (issue 7063); null for none.</summary>
    public string? EndedTogetherDismissed { get; init; }

    private bool SameViewing(UiPreferences other) =>
        TourDone == other.TourDone
        && string.Equals(EndedTogetherDismissed, other.EndedTogetherDismissed, StringComparison.Ordinal)
        && SameViewed(ReviewsViewed, other.ReviewsViewed)
        && SameViewed(ReviewsFindings, other.ReviewsFindings)
        && SameMap(ReviewsSeenHeads, other.ReviewsSeenHeads)
        && ReviewChatPrefs.Same(ReviewsChat, other.ReviewsChat);
}
