using Aw.Kernel;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The Files view's screen state: what a read, a failed read and a change put on screen.</summary>
internal sealed partial class FileMapViewModel
{
    private void Show(FileMapView view)
    {
        _current = view.Path;
        _fetching = false;
        _entries = [.. view.Entries];
        _symbolFiles = [.. view.Symbols.Files ?? []];
        _symbolsServed = view.Symbols;
        _next = view.NextCursor;
        _total = view.Total;
        Problem = string.Empty;
        Symbols = new SymbolsColumnViewModel(view.Symbols);
        Rebuild();
        Crumbs = CrumbsOf(view.Path);
        TotalsText = Labels.ContextFilesTotals(view.Totals.Files, view.Totals.Mapped, view.Totals.Suggested, view.Totals.Unmapped);
        Note = NoteText();
        FetchMoreForFilter();
    }

    private void Fail(Error error)
    {
        _all = new LazyFileRows(entries: [], symbols: null);
        _entries = [];
        _next = null;
        _total = null;
        Rows = _all;
        TotalsText = string.Empty;
        Note = string.Empty;
        Problem = error.Message;
    }

    private void Changed()
    {
        OnChanged(nameof(HasRows));
        OnChanged(nameof(IsEmptyFolder));
        OnChanged(nameof(IsNoMatch));
        OnChanged(nameof(NoMatchWord));
        OnChanged(nameof(ShownTotalsText));
        OnChanged(nameof(HasNote));
        OnChanged(nameof(HasProblem));
        OnChanged(nameof(SymbolsHeading));
    }
}
