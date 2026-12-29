using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>The entries of what a search found (<see cref="PaletteEntry"/>, continued; issue 6088).</summary>
internal sealed partial class PaletteEntry
{
    /// <summary>True for a pull request or issue a search found.</summary>
    internal bool IsFound => Id.StartsWith("pull:", StringComparison.Ordinal) || Id.StartsWith("issue:", StringComparison.Ordinal);

    /// <summary>A pull request's entry, with its repository under it; Enter opens its review page. Sindri keeps only open ones for a search.</summary>
    /// <param name="pull">The pull request.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForPull(SearchPull pull)
    {
        var number = pull.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var page = pull.Url is { } url ? BoardText.HttpsLink(url) : BoardText.GitHubLink(pull.Repo + "#" + number, "pull");
        var title = BoardText.Clean(pull.Title);
        return new("pull:" + pull.Repo + "#" + number, "#" + number + " " + title, key: string.Empty, enabled: true, control: null, page: null)
        {
            Link = DeepLink.ForReview(pull.Repo, pull.Number),
            Title = title,
            Tag = "#" + number,
            Place = BoardText.Clean(pull.Repo),
            Detail = Line(BoardText.Clean(pull.Repo), Labels.PalettePullOpen),
            HeldBy = card => page is not null && card.Link is { } link && SamePage(link, page),
        };
    }

    /// <summary>An issue's entry, with its state under it; Enter opens its sheet.</summary>
    /// <param name="issue">The issue.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForIssue(SearchIssue issue)
    {
        var title = BoardText.Clean(issue.Title);
        return new("issue:" + issue.Key, issue.Key + " " + title, key: string.Empty, enabled: true, control: null, page: null)
        {
            Link = new DeepLink(DeepLinkKind.Issue, issue.Key),
            Title = title,
            Tag = issue.Key,
            Detail = BoardText.Clean(issue.State),
            HeldBy = card => card.HasIssue && string.Equals(card.IssueKey, issue.Key, StringComparison.OrdinalIgnoreCase),
        };
    }

    private static bool SamePage(Uri one, Uri other) => string.Equals(one.AbsoluteUri.TrimEnd('/'), other.AbsoluteUri.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>The offer of a card with the typed title on a board.</summary>
    /// <param name="board">The board's name.</param>
    /// <param name="title">The title.</param>
    /// <param name="unchosen">True while the agents are not known, so Enter alone does not run it.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForNewCard(string board, string title, bool unchosen) =>
        new("newcard", Labels.PaletteNewCard(board, title), key: string.Empty, enabled: true, control: null, page: null)
        {
            NewCardTitle = title,
            IsOffer = true,
            IsAfterthought = unchosen,
            Title = Labels.PaletteAddWithTitle,
            Spoken = Labels.PaletteAddSpoken(board, title),
        };

    /// <summary>The offer of another card with the typed words, under what was found.</summary>
    /// <param name="board">The board's name.</param>
    /// <param name="title">The title.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForAnotherCard(string board, string title) =>
        new("newcard:another", Labels.PaletteAddNamed(title), key: string.Empty, enabled: true, control: null, page: null)
        {
            IsAfterthought = true,
            NewCardTitle = title,
            Detail = Labels.PaletteOnBoard(board),
        };

    /// <summary>The offer of a card for an issue no card holds: the board's add box makes the issue's card from its link.</summary>
    /// <param name="board">The board's name.</param>
    /// <param name="issue">The issue as 'owner/name#number'.</param>
    /// <param name="link">The issue's address.</param>
    /// <param name="unchosen">True while the agents or a source are not known, so Enter alone does not run it.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForIssueCard(string board, string issue, string link, bool unchosen) =>
        new("newcard:issue", Labels.PaletteAddIssue(issue), key: string.Empty, enabled: true, control: null, page: null)
        {
            NewCardTitle = link,
            IsAfterthought = unchosen,
            Detail = Labels.PaletteOnBoard(board),
        };

    /// <summary>True for the button shown when nothing has the typed name.</summary>
    public bool IsOffer { get; private init; }

    /// <summary>True for an offer that is not selected by itself (under found rows, or while the agents are not known): Enter runs it only once the arrows chose it.</summary>
    public bool IsAfterthought { get; private init; }

    /// <summary>True for a row that adds, drawn with a plus where work has its dot.</summary>
    public bool HasPlus => NewCardTitle is not null && !IsOffer;

    // what a screen reader says of the button: its own words first
    private string Spoken { get; init; } = string.Empty;
}
