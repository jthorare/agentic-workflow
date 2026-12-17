using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>
/// The concept band: the first layer of the context map. It holds the product's concepts (name, summary, size) and a synthetic Other for the unassigned nodes.
/// A search filters it the way the map's own search does: the matches and the concepts they link to stay, the rest is gone. It is loading while the read is in flight,
/// and when the map has no concepts it says why in one line and the page opens the bands unscoped.
/// </summary>
internal sealed partial class ConceptLayerViewModel : ObservableObject
{
    private readonly Action<string> _open;
    private IReadOnlyList<ConceptTileViewModel> _all = [];
    private HashSet<string>? _kept;
    private IReadOnlyList<ConceptTileViewModel> Composed { get; set; } = [];

    internal ConceptLayerViewModel(Action<string> open)
    {
        _open = open;
    }

    /// <summary>The concepts drawn, the concept of the unassigned nodes last; while a search is on, only the ones it kept.</summary>
    public IReadOnlyList<ConceptTileViewModel> Tiles { get; private set; } = [];

    /// <summary>The words of the list's column heads (#5229): the rows under them hold a name, two bare counts and a day.</summary>
    public string ColumnNameText { get; } = Labels.ContextConceptsColumnName;

    /// <summary>The head over the counts of new suggested pages.</summary>
    public string ColumnNewPagesText { get; } = Labels.ContextConceptsColumnNewPages;

    /// <summary>The head over the file counts.</summary>
    public string ColumnFilesText { get; } = Labels.ContextConceptsColumnFiles;

    /// <summary>The head over the days of the last change.</summary>
    public string ColumnChangedText { get; } = Labels.ContextConceptsColumnChanged;

    /// <summary>"Pages in no concept (12)", the link over the suggested pages column; empty when no page is in no concept or the server doesn't count them.</summary>
    public string NoConceptLinkText { get; private set; } = string.Empty;

    /// <summary>Whether the link shows.</summary>
    public bool ShowNoConceptLink => NoConceptLinkText.Length > 0;

    /// <summary>The page counted the pages in no concept: the link over the suggested pages column says how many, and goes when there is none.</summary>
    /// <param name="count">How many pages relate to no concept.</param>
    internal void SetPagesInNoConcept(int count)
    {
        var text = count > 0 ? Labels.ContextPagesNoConceptLink(count) : string.Empty;
        if (!string.Equals(text, NoConceptLinkText, StringComparison.Ordinal))
        {
            NoConceptLinkText = text;
            OnChanged(nameof(NoConceptLinkText));
            OnChanged(nameof(ShowNoConceptLink));
        }
    }

    /// <summary>The line over the cards when the glossary has no terms yet; empty otherwise.</summary>
    public string TermsNote { get; private set; } = string.Empty;

    /// <summary>Whether the terms note has words.</summary>
    public bool HasTermsNote => TermsNote.Length > 0;

    /// <summary>Whether the concepts are being read.</summary>
    public bool IsLoading { get; private set; }

    /// <summary>The line over the stage while reading.</summary>
    public string LoadingText { get; } = Labels.ContextWholeLoading;

    /// <summary>The list's accessible name.</summary>
    public string ListName { get; } = Labels.ContextConceptsListName;

    /// <summary>Whether the map has concepts to show.</summary>
    internal bool HasConcepts => _all.Count > 0;

    /// <summary>Whether the layer takes the stage: it is reading, or has concepts.</summary>
    internal bool IsOnStage => IsLoading || HasConcepts;

    /// <summary>The line that says why the map is shown without concepts, or that an open concept went away; empty when there is none to say.</summary>
    public string Note { get; private set; } = string.Empty;

    /// <summary>The tooltip over the note: the error code behind it, or null when there is none.</summary>
    public string? NoteTip { get; private set; }

    /// <summary>Whether the note has words.</summary>
    public bool HasNote => Note.Length > 0;

    /// <summary>Whether a search filters the concepts.</summary>
    internal bool SearchActive { get; private set; }

    /// <summary>Whether the search kept no concept.</summary>
    internal bool NoMatches { get; private set; }

    /// <summary>The concept with an id, or null.</summary>
    /// <param name="id">The concept's id.</param>
    /// <returns>Its tile.</returns>
    internal ConceptTileViewModel? Find(string id) => _all.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.Ordinal));

    /// <summary>A line over the concepts that keeps them on the stage (an open concept a newer map lacks).</summary>
    /// <param name="note">The line.</param>
    internal void Tell(string note)
    {
        Note = note;
        Changed();
    }

    /// <summary>A read starts.</summary>
    internal void Loading()
    {
        (IsLoading, Note, NoteTip) = (true, string.Empty, null);
        Changed();
    }

    /// <summary>The concepts were read.</summary>
    /// <param name="view">The ok answer.</param>
    /// <param name="newSuggested">Per concept id, how many suggested pages are new; null or a missing id means none.</param>
    internal void Show(ContextConceptsView view, IReadOnlyDictionary<string, int>? newSuggested = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        var tiles = (view.Concepts ?? []).Select(c => new ConceptTileViewModel(c.Id, c.Name, c.Summary, c.Size, string.Equals(c.Source, "override", StringComparison.Ordinal), terms: null, _open)
        {
            Pages = c.Pages ?? 0,
            SuggestedPages = c.SuggestedPages ?? [],
            NewSuggested = newSuggested is not null && newSuggested.TryGetValue(c.Id, out var count) ? count : 0,
            LastChanged = c.LastChanged,
            Zone = _zone,
        }).ToList();
        if (view.Other is { } other && other.Size.Total > 0)
        {
            tiles.Add(new ConceptTileViewModel(other.Id, other.Name.Length > 0 ? other.Name : Labels.ContextWholeBandOther, string.Empty, other.Size, setByPerson: false, terms: null, _open));
        }

        if (tiles.Count == 0)
        {
            Say(Labels.ContextConceptsEmpty);
            return;
        }

        (_all, IsLoading, Note) = (tiles, false, string.Empty);
        ResetSearch();
        Changed();
    }

    /// <summary>The Pages section showed some of a concept's suggested pages: its card says how many are still unseen (0 drops the line).</summary>
    /// <param name="id">The concept's id.</param>
    /// <param name="count">How many suggested pages are still unseen.</param>
    internal void SetNewSuggested(string id, int count)
    {
        ArgumentNullException.ThrowIfNull(id);
        _all = [.. _all.Select(t => string.Equals(t.Id, id, StringComparison.Ordinal) && t.NewSuggested != count ? t.WithNewSuggested(count) : t)];
        Changed();
    }

    /// <summary>The glossary was read: each card takes its concept's terms (matched by id); an empty glossary says so in one line.</summary>
    /// <param name="view">The glossary.</param>
    internal void ShowTerms(ConceptGlossaryView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var termsById = view.Concepts.ToDictionary(c => c.Id, c => c.Terms, StringComparer.Ordinal);
        _all = [.. _all.Select(t => termsById.TryGetValue(t.Id, out var terms) ? t.WithTerms(terms) : t)];
        TermsNote = string.Equals(view.State, "ok", StringComparison.Ordinal) ? string.Empty : Labels.ContextConceptsNoTerms;
        Changed();
    }

    /// <summary>The glossary was refused: one line with the code and the message; the cards keep what they have.</summary>
    /// <param name="code">The error code.</param>
    /// <param name="message">The refusal's message.</param>
    internal void TermsUnavailable(string code, string message)
    {
        TermsNote = Labels.ContextConceptsTermsUnavailable(code, message);
        Changed();
    }

    /// <summary>The server has no such route (a 404): the same as no concepts, with nothing to say.</summary>
    internal void NotServed() => Say(string.Empty);

    /// <summary>The map has no concepts yet.</summary>
    internal void Empty() => Say(Labels.ContextConceptsEmpty);

    /// <summary>The concepts are still being built.</summary>
    internal void Building() => Say(Labels.ContextConceptsBuilding);

    /// <summary>The concepts cannot be read.</summary>
    /// <param name="code">The error code.</param>
    internal void Unavailable(string code) => Say(Labels.ContextConceptsUnavailable, code);

    /// <summary>The concepts read failed: its own line, with the code in the tooltip.</summary>
    /// <param name="code">The error code.</param>
    internal void ReadFailed(string code) => Say(Labels.ContextConceptsReadFailed, code);

    /// <summary>Forgets everything (another repo is chosen).</summary>
    internal void Reset() => Say(string.Empty);

    /// <summary>The concepts whose name or summary holds the words.</summary>
    /// <param name="text">What was typed.</param>
    /// <returns>The ids of the concepts that match.</returns>
    internal IReadOnlySet<string> Matching(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : _all.Where(t => t.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || t.Summary.Contains(text, StringComparison.OrdinalIgnoreCase) || t.Terms.Any(term => term.Contains(text, StringComparison.OrdinalIgnoreCase))).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>A search resolved: only the concepts that match stay (a linked concept is not a match, #1699); the rest is gone.</summary>
    /// <param name="matches">The ids of the concepts that match.</param>
    internal void ApplySearch(IReadOnlySet<string> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);
        (_kept, SearchActive, NoMatches) = (new HashSet<string>(matches, StringComparer.Ordinal), true, matches.Count == 0);
        Changed();
    }

    /// <summary>The search ends: every concept is drawn again.</summary>
    /// <returns>True when a search was on.</returns>
    internal bool EndSearch()
    {
        if (!SearchActive)
        {
            return false;
        }

        ResetSearch();
        Changed();
        return true;
    }

    private void Say(string note, string? tip = null)
    {
        TermsNote = string.Empty;
        _all = [];
        (_pins, _wasBuilding, RebuildText) = (null, false, string.Empty);
        (IsLoading, Note, NoteTip) = (false, note, tip);
        ResetSearch();
        Changed();
    }

    private void ResetSearch() => (_kept, SearchActive, NoMatches) = (null, false, false);

    // The rows as drawn: the search's matches, and the first row of each run with one source opens its group. "Set by a person" and "Suggested" then read once per group.
    // Only with the pins route: without it the server's order mixes the sources, so a group head would sit over rows it isn't true of (the source stays in each row's tooltip and name).
    private IReadOnlyList<ConceptTileViewModel> Shown()
    {
        IReadOnlyList<ConceptTileViewModel> kept = _kept is null ? Composed : [.. Composed.Where(t => _kept.Contains(t.Id))];
        if (!PinsServed)
        {
            return kept;
        }

        var rows = new List<ConceptTileViewModel>(kept.Count);
        string? previous = null;
        foreach (var tile in kept)
        {
            var opens = previous is null ? tile.MarkText.Length > 0 : !string.Equals(previous, tile.MarkText, StringComparison.Ordinal);
            rows.Add(opens ? tile.OpeningGroup(tile.MarkText) : tile);
            previous = tile.MarkText;
        }

        return rows;
    }

    private void Changed()
    {
        Compose();
        Tiles = Shown();
        foreach (var name in (string[])[nameof(ShowNewPin), nameof(ShowAddSeveral), nameof(PinHeadText), nameof(HasPinHead), nameof(RebuildText), nameof(HasRebuildText), nameof(Tiles), nameof(IsLoading), nameof(Note), nameof(NoteTip), nameof(HasNote), nameof(SearchActive), nameof(NoMatches), nameof(TermsNote), nameof(HasTermsNote)])
        {
            OnChanged(name);
        }
    }
}
