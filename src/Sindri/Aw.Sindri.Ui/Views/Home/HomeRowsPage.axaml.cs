using System.ComponentModel;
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

/// <summary>Home as rows (home spec §7.1, U1): a click on a tab, or Left and Right on the tabs, selects a split. A read changes the tabs and rows in place, so what holds the focus keeps it. `/` focuses the first filter, J or K the first row, and Esc in the list clears the filters. A click or Enter on the line past Moving's cap opens Agents.</summary>
#pragma warning disable MA0182 // why: ShellView.axaml places it, which the analyzer cannot see
[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
internal sealed partial class HomeRowsPage : UserControl
{
    private HomeRowsViewModel? _followed;

    public HomeRowsPage()
    {
        InitializeComponent();
        HomeRowList.StopsOnFoldedHeads = true;
        HomeRowList.BackRequested += OnBack;
        HomeTabs.KeyDown += OnTabKey;
        HomeRowList.OpenRequested += (_, e) => OpenShowAll(e.Item);
        HomeRowList.AddHandler(TappedEvent, (_, e) => OpenShowAll((e.Source as Visual)?.FindAncestorOfType<Row>(includeSelf: true)?.DataContext), handledEventsToo: true);   // why: the list takes a row's tap for the cursor
        HomeRowList.AddHandler(GotFocusEvent, (_, e) => _followed?.Held = (e.Source as Visual)?.FindAncestorOfType<Row>(includeSelf: true)?.DataContext as HomeRowItem);
        // why: posted below Loaded, so the list has put a moved row's focus back before this asks whether the focus left
        HomeRowList.AddHandler(LostFocusEvent, (_, _) => Dispatcher.UIThread.Post(ForgetHeld, DispatcherPriority.Background));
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
            old.MinionTabLeaving -= OnMinionTabLeaving;
            old.PropertyChanged -= OnHomeChanged;
        }

        _followed = DataContext as HomeRowsViewModel;
        if (_followed is { } home)
        {
            home.FiltersFocusRequested += OnFiltersFocus;
            home.RowsFocusRequested += OnRowsFocus;
            home.FiltersHiding += OnFiltersHiding;
            home.MinionTabLeaving += OnMinionTabLeaving;
            home.PropertyChanged += OnHomeChanged;
        }
    }

    private void OnFiltersFocus(object? sender, EventArgs e) => _ = FirstFilter()?.Focus(NavigationMethod.Tab);

    // The first row, under the first head that is not folded, or the list itself when it has none, so Esc still reaches it.
    private void OnRowsFocus(object? sender, EventArgs e)
    {
        if (Enumerable.Range(0, HomeRowList.ItemCount).FirstOrDefault(HomeRowList.IsRowIndex, -1) is var first and >= 0)
        {
            RowKeys.FocusRow(HomeRowList, first);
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

    // The row with the focus shows past Moving's cap; with the focus gone from the list, no row does.
    private void ForgetHeld()
    {
        if (!HomeRowList.IsKeyboardFocusWithin)
        {
            _followed?.Held = null;
        }
    }

    // A line has no action but this one: the line past Moving's cap opens Agents.
    private void OpenShowAll(object? item)
    {
        if (item is HomeRowItem { IsShowAll: true })
        {
            _followed?.OpenAgents();
        }
    }

    // Esc on a row, or in the empty list.
    private void OnBack(object? sender, RowRequestEventArgs e) => _ = _followed?.ClearFilters();

    private void OnClearFilters(object? sender, RoutedEventArgs e) => _ = _followed?.ClearFilters();

    private ComboBox? FirstFilter() => HomeFilters.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault(static c => c.IsEffectivelyVisible);

    // The selected tab is All by now: Home leaves an emptied Minion split before its tab goes.
    private void OnMinionTabLeaving(object? sender, EventArgs e)
    {
        if (TabOf(HomeSplit.Minion) is { IsKeyboardFocusWithin: true } && TabOf(HomeSplit.All) is { } all)
        {
            _ = all.Focus(NavigationMethod.Tab);
        }
    }

    // The click toggled the button, and a click on the selected tab changes nothing that would set it back.
    private void OnTab(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HomeRowsViewModel home && sender is ToggleButton { DataContext: HomeTab tab } clicked)
        {
            home.Select(tab.Split);
            clicked.SetCurrentValue(ToggleButton.IsCheckedProperty, tab.IsSelected);
        }
    }

    // Left and Right on the split strip switch splits (spec §7.4); in the list they fold.
    private void OnTabKey(object? sender, KeyEventArgs e)
    {
        if (_followed is { } home && e is { Key: Key.Left or Key.Right, KeyModifiers: KeyModifiers.None })
        {
            home.Step(e.Key == Key.Right ? 1 : -1);
            e.Handled = true;
        }
    }

    // The focus on the strip goes with the split, whichever key picked it.
    private void OnHomeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (HomeTabs.IsKeyboardFocusWithin && string.Equals(e.PropertyName, nameof(HomeRowsViewModel.Split), StringComparison.Ordinal))
        {
            _ = TabOf(_followed!.Split)?.Focus(NavigationMethod.Directional);
        }
    }

    private ToggleButton? TabOf(HomeSplit split) => HomeTabs.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(b => b.DataContext is HomeTab t && t.Split == split);
}
#pragma warning restore MA0182
