namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One card removed from the board, as the "Removed" list draws it.</summary>
/// <param name="Id">The card's id.</param>
/// <param name="Title">Its title, cleaned for drawing.</param>
/// <param name="Column">The column it goes back to.</param>
/// <param name="Version">Its version, sent with the restore.</param>
internal sealed record BoardRemovedCard(string Id, string Title, string Column, long Version)
{
    /// <summary>The restore button's text.</summary>
    public static string RestoreLabel => Labels.BoardRestoreCard;

    /// <summary>The line the list draws.</summary>
    public string Text => Labels.BoardRemovedLine(Title, Column);

    /// <summary>Accessible name of the row's Restore button.</summary>
    public string RestoreName => Labels.BoardRestoreCardName(Title);
}
