namespace Aw.Sindri.Ui.Platform;

internal sealed partial record UiPreferences
{
    private bool SameQueue(UiPreferences other) =>
        string.Equals(ReviewsBoard, other.ReviewsBoard, StringComparison.Ordinal)
        && SameNames(ReviewsRepoOrder, other.ReviewsRepoOrder)
        && SameNames(ReviewsFoldedRepos, other.ReviewsFoldedRepos)
        && SameNames(ReviewsHiddenRepos, other.ReviewsHiddenRepos)
        && SameNames(ReviewsSearches, other.ReviewsSearches);

    private static bool SameNames(IReadOnlyList<string>? one, IReadOnlyList<string>? other) => (one ?? []).SequenceEqual(other ?? [], StringComparer.Ordinal);
}
