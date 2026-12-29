using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

/// <summary>"Try it" before the page shows: each new state puts the keyboard on its button, so Enter does the next step and Esc goes back.</summary>
internal sealed partial class TryPanel : UserControl
{
    private TryItViewModel? _followed;
    private TryStage _focused;

    public TryPanel()
    {
        InitializeComponent();
    }

    private TryItViewModel? Trying => DataContext as TryItViewModel;

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _followed?.PropertyChanged -= OnChanged;
        _followed = Trying;
        _followed?.PropertyChanged += OnChanged;
        _focused = TryStage.None;
        FocusOnce();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _focused = TryStage.None;   // the page was built after the state was set, or shows again
        FocusOnce();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => FocusOnce();

    // one move of the keyboard for each new state, never while the same one is redrawn
    private void FocusOnce()
    {
        if (_followed is { } trying && trying.Stage != _focused)
        {
            _focused = trying.Stage;
            Dispatcher.UIThread.Post(FocusNext, DispatcherPriority.Loaded);
        }
    }

    private void FocusNext()
    {
        Button[] order = [TryApproveButton, TryStopAgainButton, TryStartAgainButton, TryLookAgainButton, TryRetryButton, TryCancelButton];
        _ = order.FirstOrDefault(static b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })?.Focus(NavigationMethod.Tab);
    }

    private void OnApprove(object? sender, RoutedEventArgs e) => _ = Trying?.Approve();

    private void OnStop(object? sender, RoutedEventArgs e) => _ = Trying?.Stop();

    private void OnStartAgain(object? sender, RoutedEventArgs e) => _ = Trying?.StartAgain();
}
