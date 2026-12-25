namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Words for linking a card to its pull request in the Card Detail Panel (issue 6316).</summary>
internal static partial class Labels
{
    /// <summary>The heading over the field.</summary>
    internal const string BoardDetailPr = "PULL REQUEST";

    /// <summary>The field's accessible name.</summary>
    internal const string BoardDetailPrName = "Pull request";

    /// <summary>The field's placeholder.</summary>
    internal const string BoardDetailPrPrompt = "Link or owner/name#42";

    /// <summary>The button.</summary>
    internal const string BoardDetailPrLink = "Link pull request";

    /// <summary>The note after a link, until a read of the board draws the pull request.</summary>
    internal const string BoardDetailPrLinked = "The pull request is linked. The card shows it when the board is read again.";

    /// <summary>The note for text that names no pull request.</summary>
    internal const string BoardDetailPrUnread = "This is no pull request: type owner/name#42 or paste its GitHub address.";

    /// <summary>The note for a number alone on a board with no repository.</summary>
    internal const string BoardDetailPrNoRepo = "This board names no repository: type owner/name#42 or paste the pull request's GitHub address.";

    /// <summary>The note for a link Sindri refused because the card had changed; the board is read again before it shows.</summary>
    internal static string BoardDetailPrChanged(string reference) => $"{reference} was not linked, because the card had changed. Check the card and link again.";
}
