namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One saved search in the sidebar, with how many listed pull requests match it.</summary>
internal sealed class ReviewSearchViewModel(string query) : ObservableObject
{
    /// <summary>The search, which is also its name.</summary>
    public string Query { get; } = query;

    public int Count { get; private set; }

    public bool IsSelected { get; private set; }

    public string AutomationName => Labels.ReviewsSearchName(Query, Count);

    public string RemoveName => Labels.ReviewsSearchRemove(Query);

    internal void Show(int count, bool selected)
    {
        (Count, IsSelected) = (count, selected);
        OnChanged(nameof(Count));
        OnChanged(nameof(IsSelected));
        OnChanged(nameof(AutomationName));
    }
}
