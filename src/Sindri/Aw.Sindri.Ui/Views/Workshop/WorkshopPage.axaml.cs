using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The Workshop: Enter in the address opens it, and with nothing open yet the address has the focus.</summary>
internal sealed partial class WorkshopPage : UserControl
{
    private WorkshopPageViewModel? _followed;

    public WorkshopPage()
    {
        InitializeComponent();
    }

    private WorkshopPageViewModel? Page => DataContext as WorkshopPageViewModel;

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _followed?.Shown -= OnShown;
        _followed?.Marking?.Stopped -= OnMarkingStopped;
        _followed = Page;
        _followed?.Shown += OnShown;
        _followed?.Marking?.Stopped += OnMarkingStopped;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None } && Page?.TryIt is { IsOpen: true } trying)
        {
            e.Handled = true;
            trying.Back();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        OnShown(this, EventArgs.Empty);   // built because it shows: the view model said so before there was a view
    }

    // Once it is laid out: before that it can't take the focus.
    private void OnShown(object? sender, EventArgs e) => Dispatcher.UIThread.Post(FocusAddress, DispatcherPriority.Loaded);

    private void FocusAddress()
    {
        if (Page is { IsEmpty: true } && IsEffectivelyVisible)
        {
            _ = WorkshopAddress.Focus(NavigationMethod.Tab);
        }
    }

    // The form and the layer are gone, and the keyboard was in one of them.
    private void OnMarkingStopped(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        if (WorkshopMark is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
        {
            _ = WorkshopMark.Focus();
        }
    }, DispatcherPriority.Loaded);

    private void OnMark(object? sender, RoutedEventArgs e) => Page?.Mark();

    private void OnAddressKey(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            e.Handled = true;
            Page?.Open();
        }
    }

    private void OnOpen(object? sender, RoutedEventArgs e) => Page?.Open();

    private void OnBack(object? sender, RoutedEventArgs e) => Page?.Back();

    private void OnForward(object? sender, RoutedEventArgs e) => Page?.Forward();

    private void OnReload(object? sender, RoutedEventArgs e) => Page?.Reload();
}
#pragma warning restore MA0182
