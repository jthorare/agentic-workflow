using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): "Review" on a board card (issue 7055).</summary>
internal static partial class Labels
{
    internal const string BoardReviewRunning = "running";

    internal const string BoardReviewFailed = "failed";

    /// <summary>Why "Review" opens no page.</summary>
    internal const string BoardReviewUnread = "Sindri can't read which pull request this card has. Open it on GitHub with ↗.";

    internal const string ReviewBackToCard = "← Card";

    internal const string ReviewBackToCardName = "Back to the card";

    /// <summary>"Review", or "Review · 3 findings".</summary>
    internal static string BoardReviewButton(string note) => note.Length > 0 ? $"{BoardReviewPr} · {note}" : BoardReviewPr;

    /// <summary>"Review #42, 3 findings".</summary>
    internal static string BoardReviewName(string number, string note) => note.Length > 0 ? $"{BoardReviewPr} {number}, {note}" : $"{BoardReviewPr} {number}";

    /// <summary>"3 findings", "no findings, partly read" or "1 finding, older commit".</summary>
    internal static string BoardReviewFindings(int count, bool partly, bool older)
    {
        var found = count == 0 ? "no findings" : ReviewFindingsNote(count);
        return found + (older ? ", older commit" : partly ? ", partly read" : string.Empty);
    }
}
