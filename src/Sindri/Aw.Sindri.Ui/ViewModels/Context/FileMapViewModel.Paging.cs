using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The Files view's paging and filtering: the next page read ahead of the scroll, and the debounced filter over what is read.</summary>
internal sealed partial class FileMapViewModel
{
    // The rows over what is read; a search's hits stay on show until the filter is cleared. A page arriving replaces the list in one assignment.
    private void Rebuild()
    {
        _all = Unfiltered();
        if (_hits is null)
        {
            Rows = _all;
        }
    }

    private LazyFileRows Unfiltered() => new(_entries, Symbols, _next is null ? null : _total, Touched);

    private string NoteText() =>
        _hits is { } hits
            ? _hitTotal > hits.Length ? Labels.ContextFilesHitsCapped(hits.Length, _hitTotal) : string.Empty
            : SymbolsNote();

    // The server sends ok, stale or unavailable: an unavailable index gets the note for its reason.
    private string SymbolsNote() => _symbolsServed?.State switch
    {
        "ok" => Symbols?.Note(ColSymbols, _entries) ?? string.Empty,
        "stale" => Labels.Dots(Labels.ContextFilesNamesStale(_symbolsServed.Commit), Symbols?.AsOfNote),
        _ => _symbolsServed is null ? Labels.ContextMapNamesDetail : NamesDetail.For(_symbolsServed),
    };

    // The list asked for a row: near the end of what is read, the next page is read ahead of the scroll.
    private void Touched(int index)
    {
        if (_next is not null && !_fetching && index >= _entries.Length - PrefetchAhead)
        {
            _ = FetchNext();
        }
    }

    // One page at a time, in order; a page that arrives after the folder changed is dropped.
    private async Task FetchNext()
    {
        if (_next is not { } cursor || _fetching || Ports.ApiUrl() is not { } api || _repo is not { } repo)
        {
            return;
        }

        _fetching = true;
        var generation = _generation;
        var path = _current.Length == 0 ? null : _current;
        var read = await Ports.Api.FileMap(api, new FileMapQuery(repo, path, UnmappedOnly: false, Draft: false, cursor, PageSize), CancellationToken.None).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        _fetching = false;
        if (read.IsError)
        {
            StopPaging(read.Error.Message);
            return;
        }

        Accept(read.Value);
    }

    private void StopPaging(string problem)
    {
        _next = null;
        Problem = problem;
        Rebuild();
        Changed();
    }

    private void Accept(FileMapView page)
    {
        _entries = [.. _entries, .. page.Entries];
        _symbolFiles.AddRange(page.Symbols.Files ?? []);
        _next = page.NextCursor;
        _total = page.Total ?? _total;
        Symbols = new SymbolsColumnViewModel(page.Symbols with { Files = [.. _symbolFiles] });
        Rebuild();
        Note = NoteText();
        Changed();
    }

    // Typing restarts a pause; only the last text after the pause asks the server.
    private async Task Refilter()
    {
        var version = ++_filterVersion;
        await Task.Delay(FilterDelay, Ports.Clock, CancellationToken.None).ConfigureAwait(true);
        if (version != _filterVersion)
        {
            return;   // a newer keystroke took over
        }

        await Search(version).ConfigureAwait(true);
    }

    // A folder read while a filter is set asks again: the map may have moved on, or the repo changed.
    private void SearchAgain()
    {
        if (FilterText.Trim().Length > 0)
        {
            _ = Search(++_filterVersion);
        }
    }

    // The filter searches every path of the repo on the server (not just the folder shown); an empty filter goes back to the folder.
    private async Task Search(int version)
    {
        var text = FilterText.Trim();
        if (text.Length == 0)
        {
            Finish(version, hits: null, problem: null);
            return;
        }

        if (Ports.ApiUrl() is not { } api || _repo is not { } repo)
        {
            return;
        }

        var read = await Ports.Api.FileMap(api, new FileMapQuery(repo, Path: null, UnmappedOnly: false, Draft: false, Cursor: null, Limit: PageSize) { Filter = text }, CancellationToken.None).ConfigureAwait(true);
        Finish(version, read.IsSuccess ? read.Value : null, read.IsError ? Said(read.Error) : null);
    }

    // Shows what a search found (or the folder again, or the refusal), then counts the run: a reader that sees FilterRuns go up must never read the old list (#2008).
    private void Finish(int version, FileMapView? hits, string? problem)
    {
        if (version != _filterVersion)
        {
            return;
        }

        if (problem is null)
        {
            Problem = _searchFailed ? string.Empty : Problem;
            _searchFailed = false;
            ShowHits(hits);
        }
        else
        {
            Problem = problem;
            _searchFailed = true;
        }

        Note = NoteText();
        Rows = _hits is { } shown ? new LazyFileRows(shown, _hitSymbols) { ShowDirectories = true } : _all;
        // The increment is a full fence, so on arm64 too the Rows store is visible before the new count.
        _ = Interlocked.Increment(ref _filterRuns);
        Changed();
    }

    private void ShowHits(FileMapView? view)
    {
        _hits = view is null ? null : [.. view.Entries];
        _hitTotal = view?.Total ?? _hits?.Length ?? 0;
        _repoFiles = view?.Totals.Files ?? 0;
        _hitSymbols = view is null ? null : new SymbolsColumnViewModel(view.Symbols);
    }
}
