using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>The entries of what a search found (<see cref="PaletteEntry"/>, continued; issue 6088).</summary>
internal sealed partial class PaletteEntry
{
    /// <summary>True for a pull request or issue a search found.</summary>
    internal bool IsFound => Id.StartsWith("pull:", StringComparison.Ordinal) || Id.StartsWith("issue:", StringComparison.Ordinal);

    /// <summary>A pull request's entry, with its repository where a page shows its key; Enter opens its review page.</summary>
    /// <param name="pull">The pull request.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForPull(SearchPull pull)
    {
        var number = pull.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new("pull:" + pull.Repo + "#" + number, "#" + number + " " + pull.Title, pull.Repo, enabled: true, control: null, page: null) { Link = DeepLink.ForReview(pull.Repo, pull.Number) };
    }

    /// <summary>An issue's entry, with its state where a page shows its key; Enter opens its sheet.</summary>
    /// <param name="issue">The issue.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForIssue(SearchIssue issue) =>
        new("issue:" + issue.Key, issue.Key + " " + issue.Title, issue.State, enabled: true, control: null, page: null) { Link = new DeepLink(DeepLinkKind.Issue, issue.Key) };

    /// <summary>The offer of a card with the typed title on a board.</summary>
    /// <param name="board">The board's name.</param>
    /// <param name="title">The title.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForNewCard(string board, string title) => new("newcard", Labels.PaletteNewCard(board, title), key: string.Empty, enabled: true, control: null, page: null) { NewCardTitle = title };
}
