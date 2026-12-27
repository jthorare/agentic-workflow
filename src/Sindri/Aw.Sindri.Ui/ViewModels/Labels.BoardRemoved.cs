using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Words for taking a card off a board and putting it back.</summary>
internal static partial class Labels
{
    /// <summary>Card menu item that takes a card off its board.</summary>
    internal const string BoardRemoveCard = "Remove from board";

    /// <summary>Tooltip of "Remove from board".</summary>
    internal const string BoardRemoveCardTip = "Takes the card off this board. The issue, pull request, branch, worktree and run history stay, and you can restore it.";

    /// <summary>Undo button after a removal.</summary>
    internal const string BoardUndo = "Undo";

    /// <summary>Restore button of a removed card.</summary>
    internal const string BoardRestoreCard = "Restore";

    /// <summary>The header toggle of the removed cards.</summary>
    internal static string BoardRemovedCount(int count) => string.Create(CultureInfo.InvariantCulture, $"Removed ({count})");

    /// <summary>One removed card.</summary>
    internal static string BoardRemovedLine(string title, string column) => $"{title} (from {column})";

    /// <summary>The line beside Undo.</summary>
    internal static string BoardRemovedUndo(string title) => $"Removed \"{title}\" from the board.";

    /// <summary>The line of a card whose issue has another card on the board.</summary>
    internal static string BoardSameIssue(string title, string column) => $"Same issue as \"{title}\" in {column}";

    /// <summary>Accessible name of one Restore button.</summary>
    internal static string BoardRestoreCardName(string title) => $"Restore {title}";
}
