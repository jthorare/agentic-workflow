using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>
/// The command palette (<see cref="CommandPaletteViewModel"/>, continued; issue 6088): an issue of the board's repository typed as '#number', 'owner/name#number' or its link.
/// Sindri keeps no GitHub issues, so one that no card holds gets a row that adds it: the board's add box reads its title then, never the search.
/// </summary>
internal sealed partial class CommandPaletteViewModel
{
    // NonBacktracking with no clock (#5671)
    private static Regex IssueAsTyped { get; } = new(
        @"^((?<repo>[\w.-]+/[\w.-]+)?#(?<number>[0-9]{1,9})|https://github\.com/(?<repo>[\w.-]+/[\w.-]+)/issues/(?<number>[0-9]{1,9})/?([?#]\S*)?)$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        Regex.InfiniteMatchTimeout);

    // null for other words, for an issue of another repository and before a board was read
    private TypedIssue? Issue()
    {
        var typed = IssueAsTyped.Match(Query.Trim());
        if (!typed.Success || BoardRepo?.Invoke() is not { } repo)
        {
            return null;
        }

        if (typed.Groups["repo"] is { Success: true } named && !string.Equals(named.Value, repo, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var number = int.Parse(typed.Groups["number"].ValueSpan, CultureInfo.InvariantCulture);
        return number > 0 ? new TypedIssue(repo, number) : null;
    }

    // 'owner/name#number' that is not the board's: a card of those words is no card of that issue, so none is offered
    private bool NamesAnotherRepo() => IssueAsTyped.Match(Query.Trim()).Groups["repo"].Success;

    // at the end, so it moves no other row; it waits for the answer, which may say the number is a pull request's.
    // While the agents or a source are not known, Enter alone does not run it: work of this number may be there.
    private IReadOnlyList<PaletteSection> WithIssue(IReadOnlyList<PaletteSection> sections, TypedIssue issue, string query)
    {
        if (Waiting(query) || Taken(issue, query) || CardBoard?.Invoke() is not { } board)
        {
            return sections;
        }

        return [.. sections, new(Labels.PaletteAddHeading, [PaletteEntry.ForIssueCard(board, issue.Name, issue.Link, unchosen: Unsure(query))])];
    }

    // a source failed, or the agents are still read; a link can't name an agent, so it does not wait for them
    private bool Unsure(string query) => _agentsFailed || Kept(query)?.Failed.Count > 0 || (_agentsReading && !IsLink(query));

    // a card or a found pull request already stands for the number
    private bool Taken(TypedIssue issue, string query) =>
        Held.Any(card => (card.HasIssue && string.Equals(card.DisplayIssueTag, issue.Tag, StringComparison.Ordinal)) || string.Equals(card.PrNumberText, issue.Tag, StringComparison.Ordinal))
        || Kept(query)?.PullRequests.Any(pull => pull.Number == issue.Number && string.Equals(pull.Repo, issue.Repo, StringComparison.OrdinalIgnoreCase)) == true;

    private sealed record TypedIssue(string Repo, int Number)
    {
        internal string Tag => "#" + Number.ToString(CultureInfo.InvariantCulture);

        internal string Name => Repo + Tag;

        internal string Link => "https://github.com/" + Repo + "/issues/" + Number.ToString(CultureInfo.InvariantCulture);
    }
}
