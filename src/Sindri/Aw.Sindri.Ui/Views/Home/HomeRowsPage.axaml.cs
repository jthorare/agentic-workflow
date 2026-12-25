using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Controls.Rows;

namespace Aw.Sindri.Ui.Views.Home;

/// <summary>Home as rows (home spec §7.1, U1): a click on a tab selects its split, and the tab keeps keyboard focus when the tabs are drawn again. `/` focuses the first filter, J or K the first row, and Esc in the list clears the filters.</summary>
#pragma warning disable MA0182 // why: ShellView.axaml places it, which the analyzer cannot see
[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
internal sealed partial class HomeRowsPage : UserControl
{
    private HomeRowsViewModel? _followed;

    public HomeRowsPage()
    {
        InitializeComponent();
        HomeRowList.BackRequested += OnBack;
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayoutUpdated += OnLayoutUpdated;
        PlaceEmptyLine();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        LayoutUpdated -= OnLayoutUpdated;
        base.OnDetachedFromVisualTree(e);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_followed is { } old)
        {
            old.FiltersFocusRequested -= OnFiltersFocus;
            old.RowsFocusRequested -= OnRowsFocus;
            old.FiltersHiding -= OnFiltersHiding;
            old.ReadLinesHiding -= OnReadLinesHiding;
        }

        _followed = DataContext as HomeRowsViewModel;
        if (_followed is { } home)
        {
            home.FiltersFocusRequested += OnFiltersFocus;
            home.RowsFocusRequested += OnRowsFocus;
            home.FiltersHiding += OnFiltersHiding;
            home.ReadLinesHiding += OnReadLinesHiding;
        }
    }

    private void OnLayoutUpdated(object? sender, EventArgs e) => PlaceEmptyLine();

    // Places the empty line under the realized Needs you head on the rows' text edge, centred in a row height and following the text scale.
    private void PlaceEmptyLine()
    {
        if (!HomeEmptyLine.IsEffectivelyVisible)
        {
            return;
        }

        var inset = Resource("Row.Inset", 24);
        var left = inset + Resource("Row.Col.Glyph", 16) + Resource("Row.Gap", 12);
        var top = EmptyLineTop();
        if (Math.Abs(HomeEmptyLine.Margin.Left - left) > 0.01
            || Math.Abs(HomeEmptyLine.Margin.Top - top) > 0.01
            || Math.Abs(HomeEmptyLine.Margin.Right - inset) > 0.01)
        {
            HomeEmptyLine.Margin = new Thickness(left, top, inset, 0);
        }
    }

    private double EmptyLineTop()
    {
        var head = HomeRowList.GetVisualDescendants().OfType<RowGroupHeader>().FirstOrDefault(static h => h.IsVisible && h.Group is not null);
        var headBottom = head?.TranslatePoint(new Point(0, head.Bounds.Height), HomeRowList)?.Y is { } y && y > 0
            ? y
            : RowList.ListPadding + Resource("Row.GroupHeader", 28);
        var lineHeight = Resource("Type.Body.LineHeight", 20);
        var rowHeight = Math.Max(HomeRowList.RowHeight, lineHeight);
        return headBottom + ((rowHeight - lineHeight) / 2);
    }

    private double Resource(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is double number ? number : fallback;

    private void OnFiltersFocus(object? sender, EventArgs e) => _ = FirstFilter()?.Focus(NavigationMethod.Tab);

    // The first row under the first head, or the list itself when it has none, so Esc still reaches it.
    private void OnRowsFocus(object? sender, EventArgs e)
    {
        if (HomeRowList.IsRowIndex(1))
        {
            RowKeys.FocusRow(HomeRowList, 1);
        }
        else
        {
            _ = HomeRowList.Focus(NavigationMethod.Directional);
        }
    }

    // A filter ComboBox (or Clear filters when clearing) that is about to hide hands focus to the first currently-visible filter that stays, or the row list when none stay.
    private void OnFiltersHiding(object? sender, HomeFiltersHidingEventArgs e)
    {
        var combos = HomeFilters.GetVisualDescendants().OfType<ComboBox>().ToList();
        var next = combos.FirstOrDefault(c => c.IsEffectivelyVisible && c.DataContext is HomeRowFilter f && e.Staying.Contains(f)) ?? (Control)HomeRowList;
        if (e.Clearing)
        {
            FocusHandOff.Before(HomeClearFilters, next);
        }

        foreach (var combo in combos.Where(c => c.DataContext is not HomeRowFilter f || !e.Staying.Contains(f)))
        {
            FocusHandOff.Before(combo, next);
        }
    }

    // A Try again that is about to hide hands its focus to the list.
    private void OnReadLinesHiding(object? sender, EventArgs e)
    {
        FocusHandOff.Before(HomeRetry, HomeRowList);
        FocusHandOff.Before(HomeRefreshRetry, HomeRowList);
    }

    // Esc on a row, or in the empty list.
    private void OnBack(object? sender, RowRequestEventArgs e) => _ = _followed?.ClearFilters();

    private void OnClearFilters(object? sender, RoutedEventArgs e) => _ = _followed?.ClearFilters();

    private void OnRetry(object? sender, RoutedEventArgs e) => _followed?.RequestRetry();

    private ComboBox? FirstFilter() => HomeFilters.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault(static c => c.IsEffectivelyVisible);

    // A selected split replaces the tabs (their counts and the selected one are new values), so the button that was clicked is gone: focus goes to
    // the new button of the same split once it is built.
    private void OnTab(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not HomeRowsViewModel home || sender is not Control { DataContext: HomeTab tab } clicked)
        {
            return;
        }

        var hadFocus = clicked.IsKeyboardFocusWithin;
        home.Select(tab.Split);
        if (hadFocus)
        {
            Dispatcher.UIThread.Post(() => FocusTab(tab.Split), DispatcherPriority.Loaded);
        }
    }

    private void FocusTab(HomeSplit split) =>
        _ = HomeTabs.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(b => b.DataContext is HomeTab t && t.Split == split)?.Focus(NavigationMethod.Tab);
}
#pragma warning restore MA0182
