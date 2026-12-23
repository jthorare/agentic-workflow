using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Remove a card from its board, or restore it (POST /sindri/board-cards/archive, 'sindri board card remove' and 'restore'). Nothing is deleted: the Linear issue, pull request, branch,
/// worktree, run history and the card's own history stay.
/// </summary>
/// <param name="Card">The card's id.</param>
/// <param name="Archived">True (the default) to remove it, false to restore it.</param>
/// <param name="Version">The card version the caller saw; a card that moved on is SND-CARD-409. Null skips the check.</param>
public sealed record ArchiveBoardCardRequest(string Card, bool Archived = true, long? Version = null) : ICommand<BoardCardResponse>, IClassifiedCommand
{
    /// <inheritdoc/>
    public string Variant => Archived ? "remove" : "restore";

    /// <inheritdoc/>
    public bool CarriesProtectedFields => false;
}
