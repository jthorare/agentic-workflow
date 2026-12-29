using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>
/// The command palette (<see cref="CommandPaletteViewModel"/>, continued): what typing finds, the work included (issues 6445, 6088): the cards the board holds, the live agents, and the pull requests and issues Sindri keeps (CommandPaletteViewModel.Search.cs).
/// </summary>
internal sealed partial class CommandPaletteViewModel
{
    private const int FoundPerKind = 8;

    // why: fewer letters would list half the board over the commands
    private const int FewestLetters = 3;

    // why: a read slower than this no longer holds the button back; it shows, and only the arrows or a click choose it
    private static readonly TimeSpan _agentsPatience = TimeSpan.FromSeconds(2);

    private IReadOnlyList<SessionRowView> _agents = [];
    private int _agentReads;

    // true while the read of this open is on its way, and once it has been for too long; the client's own deadline ends a read that hangs
    private bool _agentsReading;
    private bool _agentsSlow;

    /// <summary>The cards the board holds now; null leaves the Cards section out.</summary>
    internal Func<IReadOnlyList<BoardCardViewModel>>? Cards { get; init; }

    /// <summary>The board's repository ('owner/name'), whose issues its 'GH-' cards are; null before a board was read.</summary>
    internal Func<string?>? BoardRepo { get; init; }

    /// <summary>True while the board is on screen and its last read worked; null or false leaves a pull request's tests out.</summary>
    internal Func<bool>? BoardIsCurrent { get; init; }

    /// <summary>Shows a card on its board; a card's entry runs it.</summary>
    internal Action<BoardCardViewModel>? OpenCard { get; init; }

    /// <summary>Reads the live sessions, once each time the palette opens (null when the read failed); null leaves the Agents section out.</summary>
    internal Func<Task<IReadOnlyList<SessionRowView>?>>? Agents { get; init; }

    /// <summary>Goes where an agent's entry points.</summary>
    internal Action<DeepLink>? OpenLink { get; init; }

    private async Task ReadAgents()
    {
        if (Agents is null)
        {
            return;
        }

        var read = ++_agentReads;
        (_agentsReading, _agentsSlow) = (true, false);
        IReadOnlyList<SessionRowView>? rows;
        try
        {
            var reading = Agents();
            if (!reading.IsCompleted)
            {
                _ = StopHolding(read);
            }

            rows = await reading.ConfigureAwait(true);
        }
        finally
        {
            if (read == _agentReads)
            {
                _agentsReading = false;
            }
        }

        if (read != _agentReads || !IsOpen)
        {
            return;
        }

        (_agents, _agentsFailed) = (rows ?? [], rows is null);
        Arrived(answered: false);
    }

    private async Task StopHolding(int read)
    {
        if (Clock is not { } clock)
        {
            return;
        }

        await Task.Delay(_agentsPatience, clock).ConfigureAwait(true);
        if (read == _agentReads && _agentsReading && IsOpen)
        {
            _agentsSlow = true;

            // why: filtering again drops a notice and scrolls to the top, and with rows showing there is nothing to add
            if (Entries.Count == 0)
            {
                Arrived(answered: false);
            }
        }
    }

    // the typed words might still name an agent
    private bool AgentsUnknown => _agentsReading || _agentsFailed;

    // the agents still on their way could match these words, so "nothing found" is not yet known; a link names no agent
    private bool AwaitsAgents(string query) => _agentsReading && query.Length >= FewestLetters && !IsLink(query);

    // Enter runs what was highlighted before a read landed. When a search answered, a found pull request or issue is held only if the arrows chose it: the answer may rank another one first.
    private void Arrived(bool answered)
    {
        var (held, follows) = (Selected, FollowsSelection);
        Refilter();

        // why: an offer the arrows chose must not turn into another row under Enter: the offer that replaces it, else nothing
        var offered = follows && held?.NewCardTitle is not null;
        var same = Successor(held, offered);
        if (offered || (same is not null && (!answered || follows || held?.IsFound != true)))
        {
            (FollowsSelection, Selected) = (follows, same);
        }

        // why: said once, with the row Enter runs: the default selection in between is never heard
        Announce();
    }

    // the row that stands where the held one did: for an offer the offer that replaces it, else the row of the same id
    private PaletteEntry? Successor(PaletteEntry? held, bool offered) =>
        Entries.FirstOrDefault(e => offered ? e.NewCardTitle is not null : string.Equals(e.Id, held?.Id, StringComparison.Ordinal));

    private void Filter()
    {
        Refilter();
        Announce();
    }

    // the rows and the default selection, not yet said
    private void Refilter()
    {
        _all ??= Build();
        _held = null;
        var query = Squeezed();
        var matching = _all.Select(s => s with { Entries = [.. s.Entries.Where(e => e.Matches(query))] }).Where(s => s.Entries.Count > 0);
        Sections = query.Length == 0 ? [.. matching, .. AgentSection(query)] : Found(matching, query);   // why: last, so the agents arriving moves no row
        Sections = Issue() is { } issue ? WithIssue(WithUnread(Sections, query), issue, query) : WithCardOffer(Sections, query);

        Entries = [.. Sections.SelectMany(s => s.Entries)];
        foreach (var entry in Entries)
        {
            entry.Mark(query);
        }

        OnChanged(nameof(IsEmpty));
        OnChanged(nameof(NoMatches));
        FollowsSelection = false;
        Selected = Entries.FirstOrDefault(e => e is { IsEnabled: true, IsAfterthought: false });
    }

    // the card offered when nothing is found, else another card under the found rows
    private IReadOnlyList<PaletteSection> WithCardOffer(IReadOnlyList<PaletteSection> found, string query) =>
        NamesAnotherRepo() ? WithUnread(found, query) : WithAnotherCard(WithUnread(found.Count == 0 ? [.. NewCardSection(query)] : found, query), query);

    private string Squeezed() => new([.. Query.Where(c => !char.IsWhiteSpace(c)).Select(char.ToLowerInvariant)]);

    // A number, a key or a link wins over words: then the work leads, whatever else matches.
    private List<PaletteSection> Found(IEnumerable<PaletteSection> matching, string query)
    {
        PaletteSection[] cards = [.. CardSection(query)];
        PaletteSection[] kept = [.. KeptSections(query)];
        var rest = matching.Concat(AgentSection(query));
        return query.Any(char.IsAsciiDigit) || IsLink(query) ? [.. cards, .. kept, .. Ranked(rest, query)] : Ranked(rest.Concat(cards).Concat(kept), query);
    }

    // A typed query puts the best match first: entries by their rank within a section, sections by their best entry (both stable), so
    // the top row, the one Enter runs, is the closest match and a page for "work" is ahead of an action with "work" inside a word.
    private static List<PaletteSection> Ranked(IEnumerable<PaletteSection> sections, string query) =>
    [
        .. sections.Select(s => s with { Entries = [.. s.Entries.OrderBy(e => e.Rank(query))] }).OrderBy(s => s.Entries.Min(e => e.Rank(query))),
    ];

    private bool RunsFound(PaletteEntry entry)
    {
        if (entry.NewCardTitle is { } title)
        {
            AddCard?.Invoke(title);
        }
        else if (entry.Card is { } card)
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

        var (repo, board) = (BoardRepo?.Invoke(), CardBoard?.Invoke());

        // why: a card holds its issue as '#number', so 'owner/name#number' of the board's repository is looked for as that
        var sought = Issue() is { } issue && !IsLink(query) ? issue.Tag : query;

        // ordered before the cut: a number typed whole, then a number holding it, then the title's words
        PaletteEntry[] found =
        [
            .. Held.Where(card => Finds(card, sought, repo))
                .Select(static card => (Card: card, Label: PaletteEntry.CardLabel(card)))
                .OrderBy(match => !Numbered(match.Card, sought))
                .ThenBy(match => PaletteEntry.Grade(match.Label, match.Card, sought))
                .Take(FoundPerKind)
                .Select(match => CardRow(match.Card, board)),   // why: a row is made only for what is shown
        ];
        return found.Length == 0 ? [] : [new PaletteSection(Labels.PaletteCards, found)];
    }

    // With nothing typed, the agents at work; typed words find any live one by its name or repository. The one waiting on you leads.
    private IEnumerable<PaletteSection> AgentSection(string query)
    {
        var found = _agents
            .Where(row => query.Length == 0 ? SessionPresentation.StateRank(row.State) <= 1 : query.Length >= FewestLetters && (Holds(PaletteEntry.ForAgent(row).Label, query) || Holds(row.Repo, query)))
            .OrderBy(static row => SessionPresentation.StateRank(row.State))
            .Take(FoundPerKind)
            .Select(AgentRow);
        PaletteEntry[] entries = [.. found];
        return entries.Length == 0 ? [] : [new PaletteSection(AgentsHeading(query), entries)];
    }

    private static bool Holds(string? text, string query) =>
        text is not null && string.Concat(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Contains(query, StringComparison.OrdinalIgnoreCase);

    // A pasted web address finds by the link alone; anything else by number or key, or by words of the title.
    private static bool Finds(BoardCardViewModel card, string query, string? repo) =>
        IsLink(query) ? Linked(card, query, repo)
        : (query.Any(char.IsAsciiDigit) && Numbered(card, query)) || (query.Length >= FewestLetters && Holds(card.DisplayTitle, query));

    private static bool IsLink(string query) => query.StartsWith("https://", StringComparison.Ordinal) || query.StartsWith("http://", StringComparison.Ordinal);

    private static bool Numbered(BoardCardViewModel card, string query) =>
        card.IssueKey.Contains(query, StringComparison.OrdinalIgnoreCase)
        || card.DisplayIssueTag.Contains(query, StringComparison.OrdinalIgnoreCase)
        || card.PrNumberText.Contains(query, StringComparison.OrdinalIgnoreCase);

    // The card's pull request (or a page under it), an issue of the board's repository by its number, or a tracker issue by its key.
    private static bool Linked(BoardCardViewModel card, string query, string? repo)
    {
        var path = query.Split('?', '#')[0].TrimEnd('/') + "/";
        if (Under(path, card.Link))
        {
            return true;
        }

        if (!card.HasIssue)
        {
            return false;
        }

        return card.DisplayIssueTag.StartsWith('#')
            ? Under(path, BoardText.GitHubLink(repo + card.DisplayIssueTag, "issues"))
            : OnTracker(path) && path.Contains("/issue/" + card.IssueKey + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static bool OnTracker(string path) =>
        Uri.TryCreate(path, UriKind.Absolute, out var uri) && string.Equals(uri.IdnHost, "linear.app", StringComparison.OrdinalIgnoreCase);

    private static bool Under(string path, Uri? page) =>
        page is not null && path.StartsWith(page.AbsoluteUri.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
}
