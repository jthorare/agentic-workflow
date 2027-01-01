namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// Go to the next pull request of the list the page was opened from (<see cref="ReviewPageViewModel"/>, continued; issue 2980). The list's order is taken at the
/// open, so a pull request that leaves the list while it is read doesn't lose the place.
/// </summary>
internal sealed partial class ReviewPageViewModel
{
    /// <summary>The list's pull requests in the order shown when the page was opened from it; empty otherwise.</summary>
    internal IReadOnlyList<(string Repo, int Number)> Trail
    {
        get;
        set
        {
            field = value;
            TrailChanged();
        }
    } = [];

    /// <summary>The pull request the page is on.</summary>
    internal (string Repo, int Number) Shown => (_repo, _number);

    /// <summary>True when the pull request on screen is one of the list it was opened from.</summary>
    public bool ShowsNext => Place >= 0;

    /// <summary>"2 of 7", and "7 of 7, the last one" at the end.</summary>
    public string PlaceText => Place < 0 ? string.Empty : Labels.ReviewPlace(Place + 1, Trail.Count);

    /// <summary>"Next pull request", or "Back to the list" on the last one.</summary>
    public string NextText => IsLast ? Labels.ReviewBackToList : Labels.ReviewNext;

    private bool IsLast => Place == Trail.Count - 1;

    private int Place
    {
        get
        {
            for (var at = 0; at < Trail.Count; at++)
            {
                if (Trail[at].Number == _number && string.Equals(Trail[at].Repo, _repo, StringComparison.Ordinal))
                {
                    return at;
                }
            }

            return -1;
        }
    }

    /// <summary>The next pull request of the list was asked for.</summary>
    internal event EventHandler<ReviewNextEventArgs>? NextRequested;

    /// <summary>Opens the next pull request of the list; on the last one goes back to the list.</summary>
    /// <returns>False when the page was not opened from a list.</returns>
    internal bool PressNext()
    {
        if (Place is not (>= 0 and var at))
        {
            return false;
        }

        if (IsLast)
        {
            GoBack();
        }
        else
        {
            var (repo, number) = Trail[at + 1];
            Chat.CarryToNext(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{repo}#{number}"));
            NextRequested?.Invoke(this, new ReviewNextEventArgs(repo, number));
        }

        return true;
    }

    private void TrailChanged()
    {
        OnChanged(nameof(ShowsNext));
        OnChanged(nameof(PlaceText));
        OnChanged(nameof(NextText));
    }
}
