using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Worktrees;

namespace Aw.Sindri.Ui.Views.Worktrees;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>
/// The Worktrees page: Sweep shows its dry run and asks first, Remove asks first, Esc backs out of either, and focus follows the view model's request
/// (the row that took a removed row's place, or the Sweep button).
/// </summary>
internal sealed partial class WorktreesPage : UserControl
{
    private WorktreesPageViewModel? _page;

    public WorktreesPage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as WorktreesPageViewModel);
    }

    private static WorktreeRowViewModel? Row(object? sender) => (sender as StyledElement)?.DataContext as WorktreeRowViewModel;

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.Escape && _page?.Escape(Row(e.Source)) == true)
        {
            e.Handled = true;   // spent on the open question; the window's Esc does nothing more
        }

        base.OnKeyDown(e);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Follow(page: null);
        base.OnDetachedFromVisualTree(e);
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Follow(DataContext as WorktreesPageViewModel);
    }

    private void Follow(WorktreesPageViewModel? page)
    {
        if (ReferenceEquals(_page, page))
        {
            return;
        }

        _page?.FocusRequested -= OnFocusRequested;
        _page = page;
        _page?.FocusRequested += OnFocusRequested;
    }

    // The rows were just read again, so their controls exist only after the next layout: focus moves then.
    private void OnFocusRequested(object? sender, EventArgs e) => Dispatcher.UIThread.Post(MoveFocus, DispatcherPriority.Loaded);

    private void MoveFocus()
    {
        if (_page is not { } page || !IsEffectivelyVisible)
        {
            return;
        }

        var frame = page.FocusTarget is { } row
            ? WorktreeRows.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => string.Equals(b.Name, "WorktreeFrame", StringComparison.Ordinal) && ReferenceEquals(b.DataContext, row))
            : null;
        _ = ((Control?)frame ?? WorktreesSweep).Focus(NavigationMethod.Tab);
    }

    // Remove, Keep and Confirm hide or disable the button that was pressed: the row takes focus first, so it is never dropped to nothing.
    // Remove then moves it on to the confirm button, which exists after the next layout.
    private void OnRemove(object? sender, RoutedEventArgs e)
    {
        var frame = (sender as Control)?.FindAncestorOfType<Border>();
        _ = frame?.Focus(NavigationMethod.Tab);
        Row(sender)?.AskRemove();
        Dispatcher.UIThread.Post(() => FocusConfirm(frame), DispatcherPriority.Loaded);
    }

    private static void FocusConfirm(Border? frame) =>
        _ = frame?.GetVisualDescendants().OfType<Button>().FirstOrDefault(static b => string.Equals(b.Name, "WorktreeRemoveConfirm", StringComparison.Ordinal))?.Focus(NavigationMethod.Tab);

    private void OnKeep(object? sender, RoutedEventArgs e)
    {
        _ = (sender as Control)?.FindAncestorOfType<Border>()?.Focus(NavigationMethod.Tab);
        Row(sender)?.Keep();
    }

    private void OnOpenInRex(object? sender, RoutedEventArgs e) => Row(sender)?.OpenInRex();

    private void OnSweepKeep(object? sender, RoutedEventArgs e) => _page?.KeepSweep();

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnRetry(object? sender, RoutedEventArgs e)
    {
        if (_page is { } page)
        {
            await page.Retry(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnSweep(object? sender, RoutedEventArgs e)
    {
        if (_page is { } page)
        {
            await page.AskSweep(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnSweepConfirm(object? sender, RoutedEventArgs e)
    {
        if (_page is { } page)
        {
            await page.ConfirmSweep(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnConfirm(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row)
        {
            _ = (sender as Control)?.FindAncestorOfType<Border>()?.Focus(NavigationMethod.Tab);
            await row.ConfirmRemove(CancellationToken.None).ConfigureAwait(true);
        }
    }
}
