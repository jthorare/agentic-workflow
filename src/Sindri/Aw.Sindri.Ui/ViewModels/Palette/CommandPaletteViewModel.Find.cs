using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>
/// The command palette (<see cref="CommandPaletteViewModel"/>, continued): what typing finds, the work included (issues 6445, 6088): the cards the board holds and the live agents.
/// </summary>
internal sealed partial class CommandPaletteViewModel
{
    private const int FoundPerKind = 8;

    // why: fewer letters would list half the board over the commands
    private const int FewestLetters = 3;

    private IReadOnlyList<SessionRowView> _agents = [];
    private int _agentReads;

    /// <summary>The cards the board holds now; null leaves the Cards section out.</summary>
    internal Func<IReadOnlyList<BoardCardViewModel>>? Cards { get; init; }

    /// <summary>Shows a card on its board; a card's entry runs it.</summary>
    internal Action<BoardCardViewModel>? OpenCard { get; init; }

    /// <summary>Reads the live sessions, once each time the palette opens; null leaves the Agents section out.</summary>
    internal Func<Task<IReadOnlyList<SessionRowView>>>? Agents { get; init; }

    /// <summary>Goes where an agent's entry points.</summary>
    internal Action<DeepLink>? OpenLink { get; init; }

    private async Task ReadAgents()
    {
        if (Agents is null)
        {
            return;
        }

        var read = ++_agentReads;
        var rows = await Agents().ConfigureAwait(true);
        if (read != _agentReads || !IsOpen)
        {
            return;
        }

        _agents = rows;
        var held = FollowsSelection ? Selected?.Id : null;
        Filter();
        if (Entries.FirstOrDefault(e => string.Equals(e.Id, held, StringComparison.Ordinal)) is { } same)
        {
            (FollowsSelection, Selected) = (true, same);   // a selection the user moved stays on its row
            Announce();
        }
    }

    private void Filter()
    {
        _all ??= Build();
        var query = new string([.. Query.Where(c => !char.IsWhiteSpace(c)).Select(char.ToLowerInvariant)]);
        var matching = _all.Select(s => s with { Entries = [.. s.Entries.Where(e => e.Matches(query))] }).Where(s => s.Entries.Count > 0);
        Sections = query.Length == 0 ? [.. AgentSection(query), .. matching] : Found(matching, query);
        Entries = [.. Sections.SelectMany(s => s.Entries)];
        OnChanged(nameof(IsEmpty));
        FollowsSelection = false;
        Selected = Entries.FirstOrDefault(e => e.IsEnabled);
        Announce();
    }

    // A number, a key or a link wins over words: then the cards lead, whatever else matches.
    private List<PaletteSection> Found(IEnumerable<PaletteSection> matching, string query)
    {
        PaletteSection[] cards = [.. CardSection(query)];
        var rest = matching.Concat(AgentSection(query));
        return query.Any(char.IsAsciiDigit) ? [.. cards, .. Ranked(rest, query)] : Ranked(rest.Concat(cards), query);
    }

    // A typed query puts the best match first: entries by their rank within a section, sections by their best entry (both stable), so
    // the top row, the one Enter runs, is the closest match and a page for "work" is ahead of an action with "work" inside a word.
    private static List<PaletteSection> Ranked(IEnumerable<PaletteSection> sections, string query) =>
    [
        .. sections.Select(s => s with { Entries = [.. s.Entries.OrderBy(e => e.Rank(query))] }).OrderBy(s => s.Entries.Min(e => e.Rank(query))),
    ];

    private bool RunsFound(PaletteEntry entry)
    {
        if (entry.Card is { } card)
        {
            OpenCard?.Invoke(card);   // the page changes before the close, as for a page's entry
        }
        else if (entry.Link is { } link)
        {
            OpenLink?.Invoke(link);
        }
        else
        {
            return false;
        }

        Close();
        return true;
    }

    private IEnumerable<PaletteSection> CardSection(string query)
    {
        if (Cards is null || query.Length == 0)
        {
            return [];
        }

        // ranked before the cut: a number typed whole leads, and is never one of the cards left out
        PaletteEntry[] found = [.. Cards().Where(card => Finds(card, query)).Select(static card => PaletteEntry.ForCard(card)).OrderBy(e => e.Rank(query)).Take(FoundPerKind)];
        return found.Length == 0 ? [] : [new PaletteSection(Labels.PaletteCards, found)];
    }

    // With nothing typed, the agents at work; typed words find any live one by its name or repository. The one waiting on you leads.
    private IEnumerable<PaletteSection> AgentSection(string query)
    {
        var found = _agents
            .Where(row => query.Length == 0 ? AtWork(row) > 0 : query.Length >= FewestLetters && (Holds(PaletteEntry.ForAgent(row).Label, query) || Holds(row.Repo, query)))
            .OrderByDescending(AtWork)
            .Take(FoundPerKind)
            .Select(static row => PaletteEntry.ForAgent(row));
        PaletteEntry[] entries = [.. found];
        return entries.Length == 0 ? [] : [new PaletteSection(Labels.PaletteAgents, entries)];
    }

    private static int AtWork(SessionRowView row) =>
        string.Equals(row.State, "asking", StringComparison.Ordinal) ? 2 : string.Equals(row.State, "running", StringComparison.Ordinal) ? 1 : 0;

    private static bool Holds(string? text, string query) =>
        text is not null && string.Concat(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Contains(query, StringComparison.OrdinalIgnoreCase);

    // A pasted link finds by the link alone; anything else by number or key, or by words of the title.
    private static bool Finds(BoardCardViewModel card, string query) =>
        query.Contains('/', StringComparison.Ordinal) ? Linked(card, query)
        : (query.Any(char.IsAsciiDigit) && Numbered(card, query)) || (query.Length >= FewestLetters && Holds(card.DisplayTitle, query));

    private static bool Numbered(BoardCardViewModel card, string query) =>
        card.IssueKey.Contains(query, StringComparison.OrdinalIgnoreCase)
        || card.DisplayIssueTag.Contains(query, StringComparison.OrdinalIgnoreCase)
        || card.PrNumberText.Contains(query, StringComparison.OrdinalIgnoreCase);

    // The card's pull request (or a page under it), a GitHub issue by its number, or a tracker issue by its key.
    private static bool Linked(BoardCardViewModel card, string query)
    {
        var path = query.Split('?', '#')[0].TrimEnd('/') + "/";
        if (card.Link is { } link && path.StartsWith(link.AbsoluteUri.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return card.HasIssue
            && (path.Contains("/issue/" + card.IssueKey + "/", StringComparison.OrdinalIgnoreCase)
                || (card.DisplayIssueTag.StartsWith('#') && path.Contains("/issues/" + card.DisplayIssueTag[1..] + "/", StringComparison.Ordinal)));
    }
}
