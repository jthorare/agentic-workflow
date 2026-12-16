using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): an issue's comment threads and their reply boxes (boards spec D5).</summary>
internal static partial class Labels
{
    /// <summary>A thread's Reply button, and its box's Post button.</summary>
    internal const string LinearReply = "Reply";

    /// <summary>The line after a posted reply.</summary>
    internal const string LinearReplied = "Replied";

    /// <summary>The line after a posted reply Linear was slow to answer.</summary>
    internal const string LinearRepliedSlow = "Replied (Linear was slow to answer)";

    /// <summary>The line after a reply with no answer; Retry sits beside it.</summary>
    internal const string LinearReplyUnknown = "Linear didn't confirm the reply. Retry?";

    /// <summary>The reply box's placeholder.</summary>
    internal const string LinearReplyPlaceholder = "Write a reply";

    /// <summary>Over replies whose first comment is older than the comments Sindri read.</summary>
    internal const string LinearThreadEarlier = "Replies to an earlier comment";

    /// <summary>The discard question's line for a typed reply.</summary>
    internal const string LinearReplyNotPosted = "Your reply isn't posted yet.";

    /// <summary>A reply box's accessible name.</summary>
    /// <param name="author">Who wrote the thread's first comment; empty when it isn't loaded.</param>
    /// <returns>"Reply to Sam Lee", or "Reply" without a name.</returns>
    internal static string LinearReplyTo(string author) => author.Length == 0 ? LinearReply : $"Reply to {author}";

    /// <summary>A thread's accessible name.</summary>
    /// <param name="author">Who wrote its first comment; empty when it isn't loaded.</param>
    /// <param name="replies">How many replies it shows.</param>
    /// <returns>"Thread by Sam Lee, 2 replies", "Comment by Sam Lee", or "Replies to an earlier comment, 1 reply".</returns>
    internal static string LinearThread(string author, int replies) =>
        author.Length == 0 ? LinearThreadEarlier + ", " + LinearReplies(replies)
        : replies == 0 ? $"Comment by {author}"
        : $"Thread by {author}, {LinearReplies(replies)}";

    /// <summary>The discard question's body with a typed reply counted.</summary>
    /// <param name="body">The body for the edits and the comment (<see cref="LinearDiscardBody"/>).</param>
    /// <param name="reply">True when a typed reply is not posted.</param>
    /// <returns>The body, with "Your reply isn't posted yet." after it when a reply is typed.</returns>
    internal static string LinearDiscardWithReply(string body, bool reply) =>
        !reply ? body : body.Length == 0 ? LinearReplyNotPosted : body + " " + LinearReplyNotPosted;

    private static string LinearReplies(int count) => count == 1 ? "1 reply" : string.Create(CultureInfo.InvariantCulture, $"{count} replies");
}
