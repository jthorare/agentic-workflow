using Aw.Kernel;
using Aw.Sindri.Ui.Api.Search;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>
/// The command palette (<see cref="CommandPaletteViewModel"/>, continued; issue 6088): the pull requests and issues Sindri keeps, what could not be read, and
/// the card offered when nothing is found. One search runs at a time: a key calls off the one before it.
/// </summary>
internal sealed partial class CommandPaletteViewModel
{
    /// <summary>How long the palette waits for the next key before it asks.</summary>
    internal static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(80);

    private SearchAnswer? _found;
    private bool _agentsFailed;

    // calls off the search on its way; null with none
    private CancellationTokenSource? _asking;

    // the squeezed text _found answers; empty before any answer
    private string _answered = string.Empty;

    /// <summary>Asks Sindri for the pull requests and issues of a text; null leaves them out.</summary>
    internal Func<string, CancellationToken, Task<Result<SearchAnswer>>>? Search { get; init; }

    /// <summary>The clock the wait before a search runs on; null asks at once.</summary>
    internal TimeProvider? Clock { get; init; }

    /// <summary>The board a card can be added to, by name; null offers none.</summary>
    internal Func<string?>? CardBoard { get; init; }

    /// <summary>Adds a card with a title to that board's first column.</summary>
    internal Action<string>? AddCard { get; init; }

    /// <summary>"Couldn't read: issues", or empty when every source answered.</summary>
    public string Unread { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when a source could not be read.</summary>
    public bool HasUnread { get; private set => Set(ref field, value); }

    // the same bounds as Sindri's: it refuses fewer letters with no digit, and a longer text
    private const int LongestSearch = 500;

    private static bool Searchable(string query) => query.Length <= LongestSearch && (query.Length >= FewestLetters || query.Any(char.IsAsciiDigit));

    // true from a key press until Sindri has answered that text
    private bool Waiting(string query) => Search is not null && Searchable(query) && !string.Equals(query, _answered, StringComparison.Ordinal);

    private async Task AskSearch()
    {
        CallOff();
        var query = Squeezed();
        if (!IsOpen || !Waiting(query))
        {
            return;
        }

        // why: disposed by this call alone, after _asking has let go of it, so Cancel never meets a disposed source
        using var asking = new CancellationTokenSource();
        _asking = asking;
        try
        {
            if (Clock is { } clock)
            {
                await Task.Delay(SearchDelay, clock, asking.Token).ConfigureAwait(true);
            }

            var found = await Search!(query, asking.Token).ConfigureAwait(true);
            if (!asking.IsCancellationRequested)
            {
                (_found, _answered) = (found.IsError ? new SearchAnswer([], [], ["pull requests", "issues"]) : found.Value, query);
                Arrived(answered: true);
            }
        }
        catch (OperationCanceledException) when (asking.IsCancellationRequested)
        {
            // the next key asked again
        }
        finally
        {
            if (ReferenceEquals(_asking, asking))
            {
                _asking = null;
            }
        }
    }

    private void CallOff()
    {
        var before = _asking;
        _asking = null;
        before?.Cancel();
    }

    // until the next answer lands, only the old rows that hold the new text stay: Enter must not open one the text no longer names
    private SearchAnswer? Kept(string query)
    {
        if (!Searchable(query) || _found is not { } found)
        {
            return null;
        }

        return !Waiting(query) ? found : new SearchAnswer(
            [.. Narrowed(found.PullRequests, PaletteEntry.ForPull, query)],
            [.. Narrowed(found.Issues, PaletteEntry.ForIssue, query)],
            []);
    }

    // in the old answer's order, ENG-120 could stay above the ENG-12 now typed: the number or key typed whole leads, then the rank
    private static IEnumerable<T> Narrowed<T>(IReadOnlyList<T> rows, Func<T, PaletteEntry> entry, string query) =>
        rows.Select(row => (Row: row, Entry: entry(row)))
            .Where(match => Holds(match.Entry, query))
            .OrderBy(match => !Named(match.Entry, query))
            .ThenBy(match => match.Entry.Rank(query))
            .Select(static match => match.Row);

    // a found row's label begins with its number or key
    private static bool Named(PaletteEntry entry, string query) =>
        entry.Label.Split(' ')[0].TrimStart('#').Equals(query.TrimStart('#'), StringComparison.OrdinalIgnoreCase);

    // the whole text in one piece: the scattered-letters match of the commands would keep a row by chance
    private static bool Holds(PaletteEntry entry, string query) =>
        entry.Label.Replace(" ", string.Empty, StringComparison.Ordinal).Contains(query, StringComparison.OrdinalIgnoreCase);

    private IEnumerable<PaletteSection> KeptSections(string query)
    {
        if (Kept(query) is not { } found)
        {
            yield break;
        }

        PaletteSection pulls = new(Labels.PalettePulls, [.. found.PullRequests.Select(PaletteEntry.ForPull)]);
        // why: the cards' tests are from the last board read, so they are said only while that read is kept current
        var held = BoardIsCurrent?.Invoke() == true ? Cards?.Invoke() ?? [] : [];
        foreach (var pull in pulls.Entries)
        {
            pull.ShowChecks(held);
        }

        PaletteSection issues = new(Labels.PaletteIssues, [.. found.Issues.Select(PaletteEntry.ForIssue)]);

        // why: the issue with exactly the typed or pasted key stands above a pull request that only names it
        PaletteSection[] ordered = found.Issues.Any(issue => NamesIssue(query, issue.Key)) ? [issues, pulls] : [pulls, issues];
        foreach (var section in ordered.Where(static s => s.Entries.Count > 0))
        {
            yield return section;
        }
    }

    private static bool NamesIssue(string query, string key) =>
        query.Equals(key, StringComparison.OrdinalIgnoreCase)
        || (IsLink(query) && (query.Split('?', '#')[0].TrimEnd('/') + "/").Contains("/issue/" + key + "/", StringComparison.OrdinalIgnoreCase));

    // only once Sindri has answered and read everything: offered earlier, the card would hold the selection when the results land
    private IEnumerable<PaletteSection> NewCardSection(string query)
    {
        if (query.Length < FewestLetters || query.Length > LongestSearch || IsLink(query) || Waiting(query) || _agentsFailed || Kept(query)?.Failed.Count > 0 || CardBoard?.Invoke() is not { } board)
        {
            return [];
        }

        return [new PaletteSection(Labels.PaletteNothingNamed, [PaletteEntry.ForNewCard(board, Query.Trim())])];
    }

    private void NameUnread(string query)
    {
        List<string> names = _agentsFailed ? ["agents"] : [];
        names.AddRange(Kept(query)?.Failed ?? []);
        Unread = names.Count == 0 ? string.Empty : Labels.PaletteUnread(string.Join(", ", names));
        HasUnread = names.Count > 0;
    }
}
