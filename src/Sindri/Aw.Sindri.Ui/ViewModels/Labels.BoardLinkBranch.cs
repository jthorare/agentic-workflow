namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Words for linking a card to a branch in the Card Detail Panel (issue 6830).</summary>
internal static partial class Labels
{
    /// <summary>The heading over the field.</summary>
    internal const string BoardDetailBranchSection = "BRANCH";

    /// <summary>The field's accessible name.</summary>
    internal const string BoardDetailBranchName = "Branch";

    /// <summary>The field's placeholder.</summary>
    internal const string BoardDetailBranchPrompt = "Branch or owner/name:branch";

    /// <summary>The button.</summary>
    internal const string BoardDetailBranchLink = "Link branch";

    /// <summary>The note after a link, until a read of the card draws the branch.</summary>
    internal const string BoardDetailBranchLinked = "The branch is linked. The card shows it when the board is read again.";

    /// <summary>The note for text that names no branch.</summary>
    internal const string BoardDetailBranchUnread = "This is no branch: type owner/name:branch or paste its GitHub address.";

    /// <summary>The note for a branch name alone on a board with no repository.</summary>
    internal const string BoardDetailBranchNoRepo = "This board names no repository: type owner/name:branch or paste its GitHub address.";
}
