namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review threads drawn under their lines (<see cref="ReviewDiffViewModel"/>, continued; #2980).</summary>
internal sealed partial class ReviewDiffViewModel
{
    private ReviewThreadPlaces _threads = ReviewThreadPlaces.None;

    /// <summary>Draws each thread under its line. A folded file stays folded: its threads stand in the conversation panel too.</summary>
    /// <param name="threads">The pull request's threads.</param>
    internal void ShowThreads(IReadOnlyList<ReviewThreadViewModel> threads)
    {
        var files = FilesByPath(Groups);
        HashSet<string> changed = new(_threads.Paths, StringComparer.Ordinal);
        _threads = new ReviewThreadPlaces(threads);
        changed.UnionWith(_threads.Paths);
        foreach (var path in changed)
        {
            if (files.TryGetValue(path, out var file))
            {
                PatchRows(file);
            }
        }
    }

    private static Dictionary<string, ReviewDiffFileViewModel> FilesByPath(IEnumerable<ReviewDiffGroupViewModel> groups) =>
        groups.SelectMany(static g => g.Files).GroupBy(static f => f.Path, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal);
}
