using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One finished card, as the fold draws it.</summary>
/// <param name="Id">The card's id.</param>
/// <param name="Title">Its title, cleaned for drawing.</param>
/// <param name="Line">Its issue key and how long ago it left the board.</param>
/// <param name="Version">Its version, sent with the reopen.</param>
internal sealed record BoardFinishedCard(string Id, string Title, string Line, long Version)
{
    /// <summary>The Reopen button's text.</summary>
    public string ReopenText { get; } = Labels.BoardReopen;

    /// <summary>Accessible name of the row's Reopen button.</summary>
    public string ReopenName => Labels.BoardReopenName(Title);

    /// <summary>The row of a card, its age measured against <paramref name="now"/>.</summary>
    internal static BoardFinishedCard Of(BoardCardRowView card, DateTimeOffset now)
    {
        var key = BoardText.Clean(card.IssueKey);
        var tag = key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) ? "#" + key[3..] : key;
        var age = card.UpdatedAt is { } at ? Labels.BoardFinishedAge(now - at) : string.Empty;
        return new BoardFinishedCard(card.Id, BoardText.Clean(card.Title), string.Join(" · ", new[] { tag, age }.Where(static part => part.Length > 0)), card.Version);
    }
}
