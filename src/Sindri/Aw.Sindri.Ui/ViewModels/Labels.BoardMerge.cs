using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a merge from a card.</summary>
internal static partial class Labels
{
    internal static string BoardMergeAsk(CardMergeView asked)
    {
        var head = asked.Head.Length > 7 ? asked.Head[..7] : asked.Head;
        var by = asked.Reviewer is null ? string.Empty : " by " + asked.Reviewer;
        return $"{BoardMergeVerb(asked.Method)} {asked.Pull} into {asked.Base} at {head}? {BoardMergeReview(asked.Review)}{by}. {BoardMergeChecks(asked.Checks)}.";
    }

    private static string BoardMergeVerb(string method)
    {
        if (string.Equals(method, "merge", StringComparison.Ordinal))
        {
            return "Merge";
        }

        return string.Equals(method, "rebase", StringComparison.Ordinal) ? "Rebase and merge" : "Squash and merge";
    }

    internal static string BoardMergeReview(string? review)
    {
        if (string.Equals(review, "approved", StringComparison.Ordinal))
        {
            return "Approved";
        }

        if (string.Equals(review, "reviewed", StringComparison.Ordinal))
        {
            return "Reviewed";
        }

        return string.Equals(review, "older", StringComparison.Ordinal) ? "No review of this head yet" : "No review yet";
    }

    internal static string BoardMergeChecks(string checks) => string.Equals(checks, "Passing", StringComparison.Ordinal) ? "Checks passed" : "Checks not passed";

    internal const string BoardMergeUnread = "Sindri hasn't read this pull request from GitHub yet.";

    internal static string BoardMerged(string pull) => $"Merged {pull}.";

    internal const string BoardAlreadyMerged = "Already merged.";
}
