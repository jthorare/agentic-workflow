namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Which threads sit under which line of the diff (#2980).</summary>
internal sealed class ReviewThreadPlaces
{
    private readonly ILookup<(string Path, int Line), ReviewThreadViewModel> _at;

    internal ReviewThreadPlaces(IEnumerable<ReviewThreadViewModel> threads)
    {
        // why: HasLine keeps only the threads that have both
        _at = threads.Where(static t => t.HasLine).ToLookup(static t => (t.Path!, t.Line!.Value));
        Paths = _at.Select(static g => g.Key.Path).ToHashSet(StringComparer.Ordinal);
    }

    internal static ReviewThreadPlaces None { get; } = new([]);

    /// <summary>The files that hold a thread.</summary>
    internal IReadOnlySet<string> Paths { get; }

    /// <summary>The threads of one line of the new file; none for a removed line.</summary>
    internal IEnumerable<ReviewThreadViewModel> At(string path, int? line) => line is { } number ? _at[(path, number)] : [];
}
