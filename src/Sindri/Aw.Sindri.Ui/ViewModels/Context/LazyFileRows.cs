using System.Collections;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>
/// The rows of a folder, built when the list asks for them: a folder of tens of thousands of entries makes a row view model
/// only for the ones scrolled to. The entries are the page-source seam: the pages read so far, with the count the server
/// says there are in all; a position past what is read is a placeholder row, never a wait. A search's hits are a list of their own
/// whose rows show each file's directory apart from its name.
/// </summary>
internal sealed class LazyFileRows : IReadOnlyList<FileRowViewModel>
{
    private readonly IReadOnlyList<FileMapEntry> _entries;
    private readonly SymbolsColumnViewModel? _symbols;
    private readonly FileRowViewModel?[] _built;
    private readonly Action<int>? _touched;

    /// <summary>Rows over entries, in order.</summary>
    /// <param name="entries">The entries read so far (a snapshot nobody appends to).</param>
    /// <param name="symbols">The folder's symbols column, or null.</param>
    /// <param name="total">How many entries there are in all, or null when all are read.</param>
    /// <param name="touched">Called with the position of each row the list asks for, so the caller can read the next page ahead of the scroll.</param>
    internal LazyFileRows(IReadOnlyList<FileMapEntry> entries, SymbolsColumnViewModel? symbols, int? total = null, Action<int>? touched = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = entries;
        _symbols = symbols;
        _touched = touched;
        Count = Math.Max(entries.Count, total ?? 0);
        _built = new FileRowViewModel?[Count];
    }

    /// <summary>Whether each row shows its file's directory dimmed before the name (a search's hits, which come from every folder).</summary>
    internal bool ShowDirectories { get; init; }

    /// <summary>How many rows the list holds.</summary>
    public int Count { get; }

    /// <summary>How many entries are read.</summary>
    internal int Loaded => _entries.Count;

    /// <summary>How many row view models exist so far (placeholders are not counted).</summary>
    internal int Built => _built.Count(static r => r is not null);

    /// <summary>The row at a position: built on first use, or a placeholder when its page is not read yet.</summary>
    /// <param name="index">The position.</param>
    public FileRowViewModel this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            _touched?.Invoke(index);
            return index >= _entries.Count ? FileRowViewModel.Placeholder() : _built[index] ??= new FileRowViewModel(_entries[index], _symbols, ShowDirectories);
        }
    }

    /// <inheritdoc />
    public IEnumerator<FileRowViewModel> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
