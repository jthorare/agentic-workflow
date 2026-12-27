namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a merge from a card.</summary>
internal static partial class Labels
{
    internal static string BoardMergeAsk(string pull, string head, string? review, string checks) =>
        $"Merge {pull} at {(head.Length > 7 ? head[..7] : head)}? {BoardMergeReview(review)}. {BoardMergeChecks(checks)}.";

    internal static string BoardMergeReview(string? review)
    {
        if (string.Equals(review, "approved", StringComparison.Ordinal))
        {
            return "Approved";
        }

        return string.Equals(review, "reviewed", StringComparison.Ordinal) ? "Reviewed" : "No review yet";
    }

    internal static string BoardMergeChecks(string checks) => string.Equals(checks, "Passing", StringComparison.Ordinal) ? "Checks passed" : "Checks not passed";

    internal static string BoardMerged(string pull) => $"Merged {pull}.";
}
