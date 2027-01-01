using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

#pragma warning disable MA0182 // why: WorkshopPage.axaml places it, which the analyzer cannot see
/// <summary>"Try it" before the page shows: each new state puts the keyboard on its button, so Enter does the next step and Esc goes back.</summary>
internal sealed partial class TryPanel : UserControl
{
    private TryItViewModel? _followed;
    private (TryStage Stage, bool Draft) _focused;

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
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_followed is { } trying && (trying.Stage, trying.HasFixDraft) != _focused)
        {
            _focused = (trying.Stage, trying.HasFixDraft);
            Dispatcher.UIThread.Post(FocusNext, DispatcherPriority.Loaded);
        }
    }

    private void FocusNext()
    {
        // why: with a draft open, Cancel comes first, so a second Enter drops the draft instead of sending it unread
        Button[] order = [TryCancelFixButton, TrySendFixButton, TryAskAgentButton, TryOpenWorkButton, TryOpenCardButton, TryApproveButton, TryStopAgainButton, TryStartAgainButton, TryLookAgainButton, TryRetryButton, TryAskFixButton, TryCancelButton];
        _ = order.FirstOrDefault(static b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })?.Focus(NavigationMethod.Tab);
    }

    private void OnAskAgent(object? sender, RoutedEventArgs e) => _ = Trying?.AskAgent();

    private void OnOpenCard(object? sender, RoutedEventArgs e) => Trying?.OpenSetupCard();

    private void OnOpenWork(object? sender, RoutedEventArgs e) => Trying?.Back();

    private void OnAskFix(object? sender, RoutedEventArgs e) => Trying?.AskFix();

    private void OnSendFix(object? sender, RoutedEventArgs e) => _ = Trying?.SendFix();

    private void OnCancelFix(object? sender, RoutedEventArgs e) => Trying?.CancelFix();

    private void OnApprove(object? sender, RoutedEventArgs e) => _ = Trying?.Approve();

    private void OnStop(object? sender, RoutedEventArgs e) => _ = Trying?.Stop();

    private void OnStartAgain(object? sender, RoutedEventArgs e) => _ = Trying?.StartAgain();
}
#pragma warning restore MA0182
