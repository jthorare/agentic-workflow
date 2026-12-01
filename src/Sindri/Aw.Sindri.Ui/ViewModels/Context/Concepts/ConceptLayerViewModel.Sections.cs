namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>The concept layer (continued): the flat row list the view draws, the tiles grouped into sections (#2976).</summary>
internal sealed partial class ConceptLayerViewModel
{
    /// <summary>
    /// What the list draws, top to bottom: Pinned (a header, up to 8 tiles, "+N more"), Changed lately, All concepts by size, then Other last.
    /// A section with no tiles has no header. Items are <see cref="ConceptTileViewModel"/>, <see cref="ConceptHeaderRow"/> or <see cref="ConceptMoreRow"/>.
    /// </summary>
    public IReadOnlyList<object> Rows
    {
        get
        {
            var tiles = Tiles;
            if (SearchActive)
            {
                return MatchRows(tiles);
            }

            var byId = new Dictionary<string, ConceptTileViewModel>(StringComparer.Ordinal);
            foreach (var tile in tiles)
            {
                _ = byId.TryAdd(tile.Id, tile);
            }

            var sections = ConceptSections.Split([.. tiles.Select(t => new ConceptSectionInput(t.Id, t.Name, t.Size.Code, t.LastChanged, t.Card.Pin is not null, IsOther(t)))], _clock.GetUtcNow());
            List<object> rows = [];
            AddSection(rows, "pinned", Labels.ContextConceptsPinned, sections.Pinned, byId);
            if (sections.MorePinned > 0)
            {
                rows.Add(new ConceptMoreRow(Labels.ContextConceptsMorePinned(sections.MorePinned)));
            }

            AddSection(rows, "active", Labels.ContextConceptsActive, sections.Active, byId);
            AddSection(rows, "all", Labels.ContextConceptsAll, sections.All, byId);
            if (sections.Other is { } other)
            {
                rows.Add(byId[other.Id]);
            }

            return rows;
        }
    }

    // A search: one list. The concepts whose name holds the typed text come first (name starts with it, then most files), the hits the server added after them.
    private IReadOnlyList<object> MatchRows(IReadOnlyList<ConceptTileViewModel> tiles)
    {
        if (tiles.Count == 0)
        {
            return [];
        }

        var named = tiles.Where(NameHoldsTyped)
            .OrderByDescending(t => t.Name.StartsWith(_typed, StringComparison.OrdinalIgnoreCase)).ThenByDescending(t => t.Size.Code).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var added = tiles.Where(t => !NameHoldsTyped(t)).OrderByDescending(t => t.Size.Code).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase);
        return [new ConceptHeaderRow("matches", Labels.ContextConceptsMatches), .. named, .. added];
    }

    private bool NameHoldsTyped(ConceptTileViewModel tile) => tile.Name.Contains(_typed, StringComparison.OrdinalIgnoreCase);

    private static void AddSection(List<object> rows, string key, string title, IReadOnlyList<ConceptSectionInput> section, Dictionary<string, ConceptTileViewModel> byId)
    {
        if (section.Count == 0)
        {
            return;
        }

        rows.Add(new ConceptHeaderRow(key, title));
        rows.AddRange(section.Select(c => byId[c.Id]));
    }

    // Sets each shown tile's bar against the biggest shown concept (Other never sets the scale); the tiles are the same objects each call.
    private static IReadOnlyList<ConceptTileViewModel> WithBars(IReadOnlyList<ConceptTileViewModel> shown)
    {
        var biggest = shown.Where(t => !IsOther(t)).Select(t => t.Size.Code).DefaultIfEmpty().Max();
        foreach (var tile in shown)
        {
            var muted = IsOther(tile);
            (tile.IsMuted, tile.BarWidth) = (muted, muted ? 0 : ConceptBar.Width(tile.Size.Code, biggest));
        }

        return shown;
    }
}
