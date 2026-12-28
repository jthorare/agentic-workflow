namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Which findings sit under which line of the diff (issue 6742).</summary>
internal sealed class ReviewFindingPlaces
{
    private readonly ILookup<(string Path, int Line), ReviewFindingViewModel> _at;

    internal ReviewFindingPlaces(IEnumerable<ReviewFindingViewModel> findings)
    {
        // why: the Where keeps only the findings that have both
        _at = findings.Where(static f => f.Path is not null && f.Line is not null).ToLookup(static f => (f.Path!, f.Line!.Value));
        Paths = _at.Select(static g => g.Key.Path).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>No findings.</summary>
    internal static ReviewFindingPlaces None { get; } = new([]);

    /// <summary>The files that hold a finding.</summary>
    internal IReadOnlySet<string> Paths { get; }

    /// <summary>The findings of one line of the new file; none for a removed line.</summary>
    internal IEnumerable<ReviewFindingViewModel> At(string path, int? line) => line is { } number ? _at[(path, number)] : [];
}
