using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// One segment of the top bar's navigation (UI spec §3.2). The entry keeps its identity when its count changes, so the
/// list's selection (the current page's highlight) is never dropped by a swap.
/// </summary>
internal sealed class NavEntry(PageId page, string label, string key, string count) : ObservableObject
{
    /// <summary>The page it opens.</summary>
    public PageId Page { get; } = page;

    /// <summary>Its label.</summary>
    public string Label { get; } = label;

    /// <summary>The G-chord's second key (§8): H, W, Q, R, C, A, ..</summary>
    public string Key { get; } = key;

    /// <summary>The count text's automation id ("NavCount.Reviews"), one per tab, so a driver reads a tab's count without matching text.</summary>
    public string CountAutomationId => "NavCount." + Page;

    /// <summary>The count from the page's view rows, or empty until its route is served.</summary>
    public string Count
    {
        get;
        internal set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            field = value;
            OnChanged(nameof(Count));
            OnChanged(nameof(HasCount));
            OnChanged(nameof(AccessibleName));
            OnChanged(nameof(CountAccessibleName));
            OnChanged(nameof(CountTip));
        }
    } = count;

    /// <summary>The segment's screen-reader name with its count ("Reviews, 2 waiting on you").</summary>
    public string AccessibleName => Page == PageId.Reviews && HasCount ? Labels.ReviewsBadgeName(Label, Count) : Label;

    /// <summary>True when there is a count to draw; an empty one takes no room (nine tabs must fit at 1,000 px).</summary>
    public bool HasCount => Count.Length > 0;

    /// <summary>True while the tab's count is the last read from before Sindri stopped (#4001).</summary>
    public bool IsCountStale
    {
        get;
        internal set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            OnChanged(nameof(IsCountStale));
            OnChanged(nameof(CountAccessibleName));
            OnChanged(nameof(CountTip));
        }
    }

    /// <summary>The count text's screen-reader name: the count, with "stale" while it is out of date.</summary>
    public string CountAccessibleName => IsCountStale && HasCount ? Labels.StaleCount(Count) : Count;

    /// <summary>Tooltip explaining a stale count; null while the count is fresh.</summary>
    public string? CountTip => IsCountStale && HasCount ? Labels.StaleCountTip : null;
}
