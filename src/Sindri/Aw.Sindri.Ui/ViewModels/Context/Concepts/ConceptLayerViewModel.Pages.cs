using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>
/// The concept layer (continued): the concepts arrive a page at a time. The first page is drawn as it comes and the later ones are added to it, so the cards drawn
/// stay the same ones, and with them the keyboard focus and the scroll position.
/// </summary>
internal sealed partial class ConceptLayerViewModel
{
    private readonly ObservableCollection<ConceptTileViewModel> _shown = [];
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _terms;

    /// <summary>Whether pages of concepts are still to come.</summary>
    internal bool IsPartial { get; private set; }

    /// <summary>The line under the cards while the later pages are read, or when one could not be; empty otherwise.</summary>
    public string PagingText { get; private set; } = string.Empty;

    /// <summary>Whether the line has words.</summary>
    public bool HasPagingText => PagingText.Length > 0;

    /// <summary>The error code behind a failed page, or null.</summary>
    public string? PagingTip { get; private set; }

    /// <summary>Whether the line carries Retry.</summary>
    public bool CanRetryPaging => PagingTip is not null;

    /// <summary>The Retry button's words.</summary>
    public string RetryText { get; } = Labels.ContextConceptsRetry;

    /// <summary>Reads the pages that are missing again (Retry).</summary>
    internal Action? RetryPaging { get; set; }

    /// <summary>A later page is being read.</summary>
    internal void ReadingMore()
    {
        (PagingText, PagingTip) = (Labels.ContextConceptsReadingMore, null);
        Changed();
    }

    /// <summary>A later page could not be read: what is drawn stays, and the line offers Retry.</summary>
    /// <param name="code">The error code.</param>
    internal void ReadingMoreFailed(string code)
    {
        (PagingText, PagingTip) = (Labels.ContextConceptsMoreFailed, code);
        Changed();
    }

    /// <summary>A later page arrived: its concepts join the ones drawn, before the concept of the unassigned nodes.</summary>
    /// <param name="page">The page.</param>
    internal void Append(ContextConceptsView page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var added = (page.Concepts ?? []).Where(c => Find(c.Id) is null).Select(c => WithKnownTerms(Tile(c, newSuggested: null))).ToList();
        _all = [.. _all.Where(t => !IsOther(t)), .. added, .. _all.Where(IsOther)];
        (IsPartial, PagingTip) = (page.Next is { Length: > 0 }, null);
        PagingText = IsPartial ? Labels.ContextConceptsReadingMore : string.Empty;
        Changed();
    }

    /// <summary>The counts of new suggested pages, worked out once every page is in.</summary>
    /// <param name="counts">The count per concept id.</param>
    internal void SetNewSuggested(IReadOnlyDictionary<string, int> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        _all = [.. _all.Select(t => counts.TryGetValue(t.Id, out var count) && t.NewSuggested != count ? t.WithNewSuggested(count) : t)];
        Changed();
    }

    /// <summary>A search is on while concepts arrive: the new ones that match are kept too.</summary>
    /// <param name="matches">The ids of the concepts that match now.</param>
    internal void KeepAlso(IReadOnlySet<string> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);
        if (_kept is null)
        {
            return;
        }

        _kept.UnionWith(matches);
        NoMatches = _kept.Count == 0;
        Changed();
    }

    private void StartPaging(ContextConceptsView? view)
    {
        (_terms, IsPartial, PagingTip) = (null, view?.Next is { Length: > 0 }, null);
        PagingText = IsPartial ? Labels.ContextConceptsReadingMore : string.Empty;
    }

    private ConceptTileViewModel Tile(ContextConcept c, IReadOnlyDictionary<string, int>? newSuggested) =>
        new(c.Id, c.Name, c.Summary, c.Size, string.Equals(c.Source, "override", StringComparison.Ordinal), terms: null, _open)
        {
            Pages = c.Pages ?? 0,
            SuggestedPages = c.SuggestedPages ?? [],
            NewSuggested = newSuggested is not null && newSuggested.TryGetValue(c.Id, out var count) ? count : 0,
            LastChanged = c.LastChanged,
            Zone = _zone,
        };

    private ConceptTileViewModel WithKnownTerms(ConceptTileViewModel tile) =>
        _terms is not null && _terms.TryGetValue(tile.Id, out var terms) ? tile.WithTerms(terms) : tile;

    // Brings the list the view holds to the cards composed, row by row: a card that reads the same is left alone, so its control, and the focus on it, survive.
    private void Sync()
    {
        List<ConceptTileViewModel> want = [.. _kept is null ? Composed : Composed.Where(t => _kept.Contains(t.Id))];
        if (want.Count == 0)
        {
            _shown.Clear();
            return;
        }

        var wanted = want.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        for (var i = _shown.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(_shown[i].Id))
            {
                _shown.RemoveAt(i);
            }
        }

        for (var i = 0; i < want.Count; i++)
        {
            Place(i, want[i]);
        }

        while (_shown.Count > want.Count)
        {
            _shown.RemoveAt(_shown.Count - 1);
        }
    }

    private void Place(int at, ConceptTileViewModel tile)
    {
        if (at >= _shown.Count || !string.Equals(_shown[at].Id, tile.Id, StringComparison.Ordinal))
        {
            _shown.Insert(at, tile);
        }
        else if (!_shown[at].ReadsAs(tile))
        {
            _shown[at] = tile;
        }
    }
}
