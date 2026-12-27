namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a merge from a card.</summary>
internal static partial class Labels
{
    internal static string BoardMergeAsk(string pull, string head, string? review) =>
        $"Merge {pull} at {(head.Length > 7 ? head[..7] : head)}? {BoardMergeReview(review)}.";

    internal static string BoardMergeReview(string? review) => review switch
    {
        "APPROVED" => "Approved",
        "CHANGES_REQUESTED" => "Changes were asked for",
        _ => "No review yet",
    };

    internal static string BoardMerged(string pull) => $"Merged {pull}.";
}
