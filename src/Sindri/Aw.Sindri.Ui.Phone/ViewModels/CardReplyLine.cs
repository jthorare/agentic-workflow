using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A reply that went to a card's agent before.</summary>
/// <param name="Head">Who sent it, and when.</param>
/// <param name="Text">What it said.</param>
internal sealed record CardReplyLine(string Head, string Text)
{
    /// <summary>The lines of a history.</summary>
    /// <param name="replies">The replies, newest first.</param>
    /// <param name="clock">Tells which ones are from today.</param>
    /// <returns>The lines, oldest first.</returns>
    internal static IReadOnlyList<CardReplyLine> Of(IReadOnlyList<CardReplyRowView> replies, TimeProvider clock) =>
        [.. replies.Reverse().Select(r => new CardReplyLine(HeadOf(r, clock), Clean(r.Text)))];

    /// <summary>Other people's text as plain text. It keeps its lines.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The plain text.</returns>
    // why: BoardText folds every line break into a space, so it runs on each line
    internal static string Clean(string? text) => string.Join('\n', (text ?? string.Empty).Split('\n').Select(BoardText.Clean)).Trim();

    /// <summary>A moment on the phone's clock: the time for today, else the day too.</summary>
    /// <param name="moment">The moment.</param>
    /// <param name="clock">Tells which day is today.</param>
    /// <returns>The words.</returns>
    internal static string When(DateTimeOffset moment, TimeProvider clock)
    {
        var at = TimeZoneInfo.ConvertTime(moment, clock.LocalTimeZone);
        return at.ToString(at.Date == clock.GetLocalNow().Date ? "HH:mm" : "d MMM, HH:mm", CultureInfo.InvariantCulture);
    }

    private static string HeadOf(CardReplyRowView reply, TimeProvider clock) =>
        $"{(reply.Caller.StartsWith("human", StringComparison.Ordinal) ? "You" : BoardText.Clean(reply.Caller))} · {When(reply.At, clock)}";
}
