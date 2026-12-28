using Aw.Kernel;
using Aw.Sindri.Ui.Api.Search;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>
/// The command palette (<see cref="CommandPaletteViewModel"/>, continued; issue 6088): the pull requests and issues Sindri keeps, what could not be read, and
/// the card offered when nothing is found. The answer to a text the user has typed past is thrown away.
/// </summary>
internal sealed partial class CommandPaletteViewModel
{
    private SearchAnswer? _found;
    private bool _agentsFailed;
    private int _searches;

    // the squeezed text _found answers; empty before any answer
    private string _answered = string.Empty;

    /// <summary>Asks Sindri for the pull requests and issues of a text; null leaves them out.</summary>
    internal Func<string, Task<Result<SearchAnswer>>>? Search { get; init; }

    /// <summary>True when there is a board a card can be added to; null offers none.</summary>
    internal Func<bool>? CanAddCard { get; init; }

    /// <summary>Adds a card with a title to the board's first column.</summary>
    internal Action<string>? AddCard { get; init; }

    /// <summary>"Couldn't read: issues", or empty when every source answered.</summary>
    public string Unread { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when a source could not be read.</summary>
    public bool HasUnread { get; private set => Set(ref field, value); }

    // the same floor as Sindri's: fewer letters and no digit finds nothing
    private static bool Searchable(string query) => query.Length >= FewestLetters || query.Any(char.IsAsciiDigit);

    private async Task AskSearch()
    {
        var read = ++_searches;
        var query = Squeezed();
        if (Search is null || !IsOpen || !Searchable(query) || string.Equals(query, _answered, StringComparison.Ordinal))
        {
            return;
        }

        var found = await Search(query).ConfigureAwait(true);
        if (read != _searches || !IsOpen)
        {
            return;
        }

        (_found, _answered) = (found.IsError ? new SearchAnswer([], [], ["pull requests", "issues"]) : found.Value, query);
        Arrived();
    }

    private SearchAnswer? Answer(string query) => string.Equals(query, _answered, StringComparison.Ordinal) ? _found : null;

    private IEnumerable<PaletteSection> KeptSections(string query)
    {
        if (Answer(query) is not { } found)
        {
            yield break;
        }

        if (found.PullRequests.Count > 0)
        {
            yield return new PaletteSection(Labels.PalettePulls, [.. found.PullRequests.Select(PaletteEntry.ForPull)]);
        }

        if (found.Issues.Count > 0)
        {
            yield return new PaletteSection(Labels.PaletteIssues, [.. found.Issues.Select(PaletteEntry.ForIssue)]);
        }
    }

    // only once Sindri has answered: offered earlier, the card would hold the selection when the results land
    private IEnumerable<PaletteSection> NewCardSection(string query)
    {
        if (query.Length < FewestLetters || IsLink(query) || (Search is not null && Answer(query) is null) || CanAddCard?.Invoke() != true)
        {
            return [];
        }

        return [new PaletteSection(Labels.NoMatches, [PaletteEntry.ForNewCard(Query.Trim())])];
    }

    private void NameUnread(string query)
    {
        List<string> names = _agentsFailed ? ["agents"] : [];
        names.AddRange(Answer(query)?.Failed ?? []);
        Unread = names.Count == 0 ? string.Empty : Labels.PaletteUnread(string.Join(", ", names));
        HasUnread = names.Count > 0;
    }
}
