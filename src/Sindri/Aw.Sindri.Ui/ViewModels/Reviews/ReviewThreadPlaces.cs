namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Which threads sit under which line of the diff (#2980).</summary>
internal sealed class ReviewThreadPlaces
{
    private readonly ILookup<(string Path, bool OldSide, int Line), ReviewThreadViewModel> _at;

    internal ReviewThreadPlaces(IEnumerable<ReviewThreadViewModel> threads)
    {
        List<ReviewThreadViewModel> all = [.. threads];

        // why: HasLine keeps only the threads that have both
        _at = all.Where(static t => t.HasLine).ToLookup(static t => (t.Path!, t.IsOldSide, t.Line!.Value));
        // why: the Where keeps only the threads that have a path
        Counts = all.Where(static t => t.Path is not null).CountBy(static t => t.Path!, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
    }

    internal static ReviewThreadPlaces None { get; } = new([]);

    /// <summary>How many threads each file has, the outdated ones too.</summary>
    internal IReadOnlyDictionary<string, int> Counts { get; }

    /// <summary>The threads of one line of the diff, by the number each was written on: the new file's, or the old one's for a removed line.</summary>
    internal IEnumerable<ReviewThreadViewModel> At(string path, int? oldLine, int? newLine) =>
        (newLine is { } added ? _at[(path, false, added)] : []).Concat(oldLine is { } removed ? _at[(path, true, removed)] : []);
}
