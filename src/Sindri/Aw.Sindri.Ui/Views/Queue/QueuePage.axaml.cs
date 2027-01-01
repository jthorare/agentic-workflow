using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Layout;

namespace Aw.Sindri.Ui.Views.Queue;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The Queue page; a row's title click opens its sheet, and Create item opens the form.</summary>
internal sealed partial class QueuePage : UserControl
{
    private ViewModels.Queue.QueueViewModel? _queue;

    public QueuePage()
    {
        InitializeComponent();
        AddHandler(ItemRow.OpenEvent, OnOpen);
        AddHandler(ItemRow.SelectEvent, OnSelect);
        DataContextChanged += (_, _) => Follow();
        this.FindControl<Border>("QueuePanel")!.SizeChanged += (_, _) => Replan();   // why: the panel is in the page's own XAML
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PageLayout.PlanProperty && this.FindControl<Grid>("QueueHeader") is { } header)
        {
            PageLayout.Apply(header, PageLayout.GetPlan(this));   // the same columns as the rows, so they line up
        }
    }

    // The columns follow the room the table has and what the rows hold, not the window's width (#2551).
    private void Follow()
    {
        _queue?.PropertyChanged -= OnQueueChanged;
        _queue = (DataContext as ShellViewModel)?.Queue;
        _queue?.PropertyChanged += OnQueueChanged;

        Replan();
    }

    private void OnQueueChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(ViewModels.Queue.QueueViewModel.ShowsRepoColumn), StringComparison.Ordinal)
            || string.Equals(e.PropertyName, nameof(ViewModels.Queue.QueueViewModel.ShowsActionColumn), StringComparison.Ordinal)
            || string.Equals(e.PropertyName, nameof(ViewModels.Queue.QueueViewModel.IsClosedOpen), StringComparison.Ordinal)
            || string.Equals(e.PropertyName, nameof(ViewModels.Queue.QueueViewModel.ClosedCount), StringComparison.Ordinal))
        {
            Replan();
        }
    }

    // The room the columns have: the panel less its 1 px border a side and the rows' 16 px padding a side.
    private const double PanelBorder = 2;
    private const double RowPadding = 32;

    private void Replan()
    {
        if (_queue is not null && this.FindControl<Border>("QueuePanel") is { Bounds.Width: > 0 } panel)
        {
            var hasClosed = _queue.IsClosedOpen && _queue.ClosedRows.Count > 0;
            PageLayout.SetPlan(this, new PageLayout.ColumnPlan(panel.Bounds.Width - PanelBorder - RowPadding, _queue.ShowsRepoColumn, _queue.ShowsActionColumn, hasClosed));
        }
    }

    // Focus arriving on a row, or on a control in it, selects it: the selection is the focus (§3.3).
    private void OnSelect(object? sender, RoutedEventArgs e)
    {
        if (ItemRow.ItemIdOf(e) is { Length: > 0 } id && DataContext is ShellViewModel shell)
        {
            shell.Queue.Select(id, ViewModels.Queue.QueueScope.Page);
        }
    }

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (ItemRow.ItemIdOf(e) is { Length: > 0 } id && DataContext is ShellViewModel shell)
        {
            shell.Queue.Select(id, ViewModels.Queue.QueueScope.Page);
            shell.OpenItem(id);
        }
    }

    private void OnMate(object? sender, RoutedEventArgs e) => _ = (DataContext as ShellViewModel)?.PressMate();

    private void OnSegmentAll(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Queue.Filter(ViewModels.Queue.QueueFilter.All);

    private void OnSegmentRunning(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Queue.Filter(ViewModels.Queue.QueueFilter.Running);

    private void OnRepoChosen(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: string repo } && DataContext is ShellViewModel shell)
        {
            shell.Queue.ChooseRepo(repo);
        }
    }

    private void OnClosedToggle(object? sender, RoutedEventArgs e) => _ = (DataContext as ShellViewModel)?.ToggleClosed(CancellationToken.None);

    private void OnClearFilter(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Queue.ClearFilter();

    private void OnRetry(object? sender, RoutedEventArgs e) => _ = (DataContext as ShellViewModel)?.RetryQueue();

    private void OnSindriTab(object? sender, RoutedEventArgs e) => PickTab(linear: false, sender);

    private void OnLinearTab(object? sender, RoutedEventArgs e) => PickTab(linear: true, sender);

    // A toggle flips itself on a click; the tab shown is the view model's, so a click on the tab already on leaves it on.
    private void PickTab(bool linear, object? sender)
    {
        if (DataContext is not ShellViewModel shell)
        {
            return;
        }

        shell.Linear.Choose(linear);
        if (sender is ToggleButton button)
        {
            button.IsChecked = linear ? shell.Linear.IsLinear : shell.Linear.IsSindri;
        }
    }

    private void OnBoardLayout(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Board.Choose(board: true);

    private void OnListLayout(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Board.Choose(board: false);

    private void OnWallLayout(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Board.ChooseWall();

    // Left and Right move between Board, List and Wall, Home and End to the first and the last; focus follows the pick.
    private void OnLayoutKey(object? sender, KeyEventArgs e) =>
        HandleTabKey(e, static (shell, name) => shell.Board.MoveTab(name), shell => this.FindControl<Button>(shell.Board.IsBoard ? "WorkLayoutBoard" : shell.Board.IsWall ? "WorkLayoutWall" : "WorkLayoutList"));

    // Left and Right move between the two tabs, Home and End to the first and the last; focus follows the pick.
    private void OnSwitchKey(object? sender, KeyEventArgs e) =>
        HandleTabKey(e, static (shell, name) => shell.Linear.MoveTab(name), shell => this.FindControl<ToggleButton>(shell.Linear.IsLinear ? "WorkTabLinear" : "WorkTabSindri"));

    private void HandleTabKey(KeyEventArgs e, Func<ShellViewModel, string, bool> move, Func<ShellViewModel, Control?> target)
    {
        var name = TabKeyName(e.Key);
        if (name is null || e.KeyModifiers != KeyModifiers.None || DataContext is not ShellViewModel shell || !move(shell, name))
        {
            return;
        }

        e.Handled = true;
        _ = target(shell)?.Focus(NavigationMethod.Directional);
    }

    private static string? TabKeyName(Key key)
    {
        if (key is Key.Left or Key.Right or Key.Home or Key.End)
        {
            return key.ToString();
        }

        return null;
    }

    private void OnCreate(object? sender, RoutedEventArgs e)
    {
        OpenerNote.Raise(this, sender);
        if (DataContext is not ShellViewModel shell)
        {
            return;
        }

        if (shell.Board.IsList && shell.Linear.IsLinear)
        {
            shell.OpenNewIssue();   // the button reads "New issue" on the Linear view
        }
        else
        {
            shell.Create.Open();
        }
    }

    private void OnShowHeld(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Queue.ShowHeld(ViewModels.Queue.QueueScope.Page);

    private void OnPanelEntered(object? sender, PointerEventArgs e) => (DataContext as ShellViewModel)?.Queue.Hold(holding: true);

    private void OnPanelExited(object? sender, PointerEventArgs e) => (DataContext as ShellViewModel)?.Queue.Hold(holding: false);
}
#pragma warning restore MA0182
