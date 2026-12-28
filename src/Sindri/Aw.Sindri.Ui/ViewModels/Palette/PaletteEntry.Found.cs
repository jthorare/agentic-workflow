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
        return new("pull:" + pull.Repo + "#" + number, "#" + number + " " + pull.Title, key: string.Empty, enabled: true, control: null, page: null)
        {
            Link = DeepLink.ForReview(pull.Repo, pull.Number),
            Title = pull.Title,
            Tag = "#" + number,
            Detail = Line(pull.Repo, Labels.PalettePullOpen),
            HeldBy = card => page is not null && card.Link == page,
        };
    }

    /// <summary>An issue's entry, with its state under it; Enter opens its sheet.</summary>
    /// <param name="issue">The issue.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForIssue(SearchIssue issue) =>
        new("issue:" + issue.Key, issue.Key + " " + issue.Title, key: string.Empty, enabled: true, control: null, page: null)
        {
            Link = new DeepLink(DeepLinkKind.Issue, issue.Key),
            Title = issue.Title,
            Tag = issue.Key,
            Detail = issue.State,
            HeldBy = card => card.HasIssue && string.Equals(card.IssueKey, issue.Key, StringComparison.OrdinalIgnoreCase),
        };

    /// <summary>The offer of a card with the typed title on a board.</summary>
    /// <param name="board">The board's name.</param>
    /// <param name="title">The title.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForNewCard(string board, string title) => new("newcard", Labels.PaletteNewCard(board, title), key: string.Empty, enabled: true, control: null, page: null) { NewCardTitle = title };
}
