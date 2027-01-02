namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Where the person is in the list (<see cref="ReviewsPageViewModel"/>, continued; issue 2980).</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>The queue on screen, top to bottom; a folded repo's rows are not on screen.</summary>
    /// <returns>The pull requests.</returns>
    internal IReadOnlyList<(string Repo, int Number)> QueueOrder() => [.. Repos.Where(static r => r.IsOpen).SelectMany(static r => r.Rows).Select(static r => (r.Repo, r.Number))];

    /// <summary>The list shows again after a review page: the row to put the focus on ("owner/name#42").</summary>
    internal event EventHandler<ReviewPlaceEventArgs>? PlaceAsked;

    /// <summary>Puts the list on the last pull request read; when it has left the list, on the next one of the trail that is still there.</summary>
    /// <param name="trail">The order the list had.</param>
    /// <param name="repo">The repo read last.</param>
    /// <param name="number">The PR read last.</param>
    internal void ShowPlace(IReadOnlyList<(string Repo, int Number)> trail, string repo, int number)
    {
        var shown = QueueOrder().ToHashSet();
        var at = Math.Max(0, trail.ToList().IndexOf((repo, number)));
        var (place, shownNumber) = trail.Skip(at).Concat(trail.Take(at).Reverse()).Prepend((Repo: repo, Number: number)).FirstOrDefault(shown.Contains);
        if (place is not null)
        {
            PlaceAsked?.Invoke(this, new ReviewPlaceEventArgs(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{place}#{shownNumber}")));
        }
    }
}
