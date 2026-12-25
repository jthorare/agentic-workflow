using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): commenting on lines and sending a review (issue 3099).</summary>
internal static partial class Labels
{
    internal const string ReviewSending = "Sending…";
    internal const string ReviewSentText = "Sent to GitHub.";
    internal const string ReviewAlreadySent = "GitHub already has this review.";
    internal const string ReviewSentEarlier = "GitHub already has the review from your earlier press. Nothing new was sent. What is still here was not in every press, so GitHub may not have it.";
    internal const string ReviewMoved = "The pull request has new commits. Nothing was sent. Read the changes, then send again.";
    internal const string ReviewLineRefused = "GitHub refused a line comment, so nothing was sent. Your text is still here.";
    internal const string ReviewReadBack = "Your saved draft was read back. Check it and press again.";
    internal const string ReviewNothingToSend = "Write something, or comment on a line first.";
    internal const string ReviewAdrift = "These comments no longer match a line. Copy what you need and remove them, then send.";
    internal const string ReviewDiffUnread = "The diff couldn't be read, so your line comments can't be sent. Reload and send again.";

    internal static string ReviewNotSent(string why) => $"Not sent. {why} Your text is still here.";

    internal static string ReviewCommentOn(int line) => string.Create(CultureInfo.InvariantCulture, $"Comment on line {line}");

    internal static string ReviewPending(int comments) => comments switch
    {
        0 => string.Empty,
        1 => "1 comment not sent yet",
        _ => string.Create(CultureInfo.InvariantCulture, $"{comments} comments not sent yet"),
    };
}
