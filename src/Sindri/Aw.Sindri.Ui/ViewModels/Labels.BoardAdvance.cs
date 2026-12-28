namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a board card's steps and of its question before it advances into a done column (issue 6340).</summary>
internal static partial class Labels
{
    /// <summary>Tip and spoken reason of a "Merged" step whose answer isn't known.</summary>
    internal const string BoardMergeNotKnown = "Sindri doesn't know if this pull request merged.";

    /// <summary>The note of a linked PR that was closed without a merge.</summary>
    internal const string BoardPrClosed = "PR closed, not merged";

    /// <summary>The question when the pull request is open.</summary>
    internal static string BoardAdvanceOpen(string pr, string column) => $"PR {pr} is still open. {MoveQuestion(column)}";

    /// <summary>The question when the pull request is a draft.</summary>
    internal static string BoardAdvanceDraft(string pr, string column) => $"PR {pr} is still a draft. {MoveQuestion(column)}";

    /// <summary>The question when the pull request was closed without a merge.</summary>
    internal static string BoardAdvanceClosed(string pr, string column) => $"PR {pr} was closed without a merge. {MoveQuestion(column)}";

    /// <summary>The question when the pull request's state isn't known.</summary>
    internal static string BoardAdvanceNotKnown(string pr, string column) => $"Sindri doesn't know if PR {pr} merged. {MoveQuestion(column)}";

    /// <summary>The button that moves the card.</summary>
    internal static string BoardAdvanceConfirm(string column) => $"Yes, move to {column}";

    /// <summary>The accessible name of the button that leaves the card where it is.</summary>
    internal static string BoardAdvanceKeepName(string column) => $"{Keep} the card in {column}";

    private static string MoveQuestion(string column) => $"Move the card to {column}?";
}
