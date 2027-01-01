namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words on a finding's buttons and states (<see cref="Labels"/>, continued; issue 6742).</summary>
internal static partial class Labels
{
    public const string ReviewPost = "Post to GitHub";
    public const string ReviewEdit = "Edit";
    public const string ReviewDismiss = "Dismiss";
    public const string ReviewUndo = "Undo";
    public const string ReviewDismissed = "Dismissed";
    public const string ReviewPosting = "Posting…";
    public const string ReviewPosted = "Posted to GitHub";
    public const string ReviewAlreadyPosted = "It was already on the pull request. The new text wasn't sent.";
    public const string ReviewNoPostOlder = "Made for an older commit, so it can't be posted on a line. Run the review again.";
    public const string ReviewNoPostLine = "The change shows no line for this finding, so it can't be posted.";
    public const string ReviewUnsure = "Not sure it was posted, look on GitHub.";
    public const string ReviewCommentPosted = "Comment posted";
    public const string ReviewCommentName = "Comment to post";

    private static KeyValuePair<string, string>[] ReviewFindingActions() =>
    [
        new("PostReviewFinding", "Post review finding"),
        new("SubmitPullReview", "Submit pull request review"),
    ];

    internal static string ReviewNotPosted(string why) => why.StartsWith("Not posted", StringComparison.Ordinal) ? why : "Not posted: " + why;
}
