using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The person's own searches beside the two fixed entries (<see cref="ReviewsPageViewModel"/>, continued; issue 2980). A search reads the pull requests already
/// listed, of both entries, so it costs GitHub nothing. A pasted pull request link opens it.
/// </summary>
internal sealed partial class ReviewsPageViewModel
{
    private string? _login;

    /// <summary>The search field's text; empty shows the picked entry.</summary>
    public string SearchText
    {
        get;
        set
        {
            var text = value ?? string.Empty;
            if (string.Equals(field, text, StringComparison.Ordinal))
            {
                return;
            }

            field = text;
            OnChanged(nameof(SearchText));
            OnChanged(nameof(IsSearching));
            RebuildQueue();
        }
    } = string.Empty;

    /// <summary>True while the field holds something.</summary>
    public bool IsSearching => SearchText.Trim().Length > 0;

    /// <summary>True when what is typed is a search not yet saved.</summary>
    public bool CanSaveSearch => IsSearching && !ReviewQuery.TryLink(SearchText, out _, out _) && Searches.All(s => !string.Equals(s.Query, SearchText.Trim(), StringComparison.Ordinal));

    /// <summary>The saved searches, in the order saved.</summary>
    public ObservableCollection<ReviewSearchViewModel> Searches { get; } = [];

    public bool HasSearches => Searches.Count > 0;

    /// <summary>Enter in the field: opens the pull request a link names.</summary>
    /// <returns>True when it opened one.</returns>
    internal bool SubmitSearch()
    {
        if (!ReviewQuery.TryLink(SearchText, out var repo, out var number))
        {
            return false;
        }

        SearchText = string.Empty;
        OpenRequested?.Invoke(this, new ReviewOpenRequestedEventArgs(Navigation.DeepLink.ForReview(repo, number)));
        return true;
    }

    internal Task SaveSearch()
    {
        if (!CanSaveSearch)
        {
            return Task.CompletedTask;
        }

        Searches.Add(new ReviewSearchViewModel(SearchText.Trim()));
        return KeepSearches();
    }

    internal Task RemoveSearch(ReviewSearchViewModel search)
    {
        if (!Searches.Remove(search))
        {
            return Task.CompletedTask;
        }

        if (string.Equals(SearchText.Trim(), search.Query, StringComparison.Ordinal))
        {
            SearchText = string.Empty;
        }

        return KeepSearches();
    }

    private Task KeepSearches()
    {
        RebuildQueue();
        string[] kept = [.. Searches.Select(static s => s.Query)];
        return Remember(p => p with { ReviewsSearches = kept });
    }

    private void RestoreSearches(IReadOnlyList<string>? stored) => Patch.To(Searches, [.. (stored ?? []).Select(static q => new ReviewSearchViewModel(q))]);

    private IEnumerable<ReviewRowViewModel> AllRows() =>
        Groups.SelectMany(static g => g.Sections).SelectMany(static s => s.Rows).DistinctBy(static r => r.Ref, StringComparer.Ordinal);

    private void CountSearches()
    {
        var rows = AllRows().Where(r => !_hidden.Contains(r.Repo)).ToList();
        var typed = SearchText.Trim();
        foreach (var search in Searches)
        {
            search.Show(rows.Count(r => ReviewQuery.Matches(r, search.Query, _login)), string.Equals(search.Query, typed, StringComparison.Ordinal));
        }

        OnChanged(nameof(HasSearches));
        OnChanged(nameof(CanSaveSearch));
    }
}
