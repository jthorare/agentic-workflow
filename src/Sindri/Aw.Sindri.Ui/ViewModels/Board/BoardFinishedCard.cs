using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One finished card, as the fold draws it. A redraw keeps the row of a card that reads the same, so focus stays on its button.</summary>
/// <param name="id">The card's id.</param>
/// <param name="title">Its title, cleaned for drawing.</param>
/// <param name="line">Its issue key and how long ago it left the board.</param>
/// <param name="version">Its version, sent with the reopen.</param>
/// <param name="badge">What it says about its proof, or null until the board's outcomes are read.</param>
internal sealed class BoardFinishedCard(string id, string title, string line, long version, BoardProofBadge? badge = null) : ObservableObject
{
    /// <summary>The card's id.</summary>
    public string Id { get; } = id;

    /// <summary>Its title, cleaned for drawing.</summary>
    public string Title { get; } = title;

    /// <summary>Its issue key and how long ago it left the board.</summary>
    public string Line { get; } = line;

    /// <summary>Its version, sent with the reopen.</summary>
    public long Version { get; } = version;

    /// <summary>What the card says about its proof, or null until the board's outcomes are read.</summary>
    public BoardProofBadge? Badge { get; } = badge;

    /// <summary>True when the row shows a badge.</summary>
    public bool HasBadge => Badge is not null;

    /// <summary>The badge for a screen reader.</summary>
    public string BadgeName => Badge?.NameFor(Title) ?? string.Empty;

    /// <summary>Why the last reopen of this card was refused; empty when it wasn't.</summary>
    public string FailedText
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(HasFailed));
        }
    } = string.Empty;

    /// <summary>True when <see cref="FailedText"/> says something.</summary>
    public bool HasFailed => FailedText.Length > 0;

    /// <summary>The Reopen button's text.</summary>
    public string ReopenText { get; } = Labels.BoardReopen;

    /// <summary>Accessible name of the row's Reopen button.</summary>
    public string ReopenName => Labels.BoardReopenName(Title);

    /// <summary>The row of a card, its age measured against <paramref name="now"/>.</summary>
    internal static BoardFinishedCard Of(BoardCardRowView card, DateTimeOffset now, BoardProofBadge? badge = null)
    {
        var key = BoardText.Clean(card.IssueKey);
        var tag = key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) ? "#" + key[3..] : key;
        var age = card.UpdatedAt is { } at ? Labels.AgoWords(now - at) : string.Empty;
        var detail = string.Join(" · ", new[] { tag, age }.Where(static part => part.Length > 0));
        return new BoardFinishedCard(card.Id, BoardText.Clean(card.Title), detail, card.Version, badge);
    }

    /// <summary>True when <paramref name="other"/> is the same card and reads the same.</summary>
    internal bool ReadsAs(BoardFinishedCard other) =>
        Version == other.Version && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(Title, other.Title, StringComparison.Ordinal) && string.Equals(Line, other.Line, StringComparison.Ordinal)
        && Badge == other.Badge;

    /// <summary>True when the card's title or issue key holds the filter's words; an empty filter matches every card.</summary>
    internal bool Matches(string query) =>
        string.IsNullOrWhiteSpace(query) || Title.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) || Line.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);
}
