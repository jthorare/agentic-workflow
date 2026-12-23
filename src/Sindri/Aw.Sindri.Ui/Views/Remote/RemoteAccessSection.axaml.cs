using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Remote;

namespace Aw.Sindri.Ui.Views.Remote;

/// <summary>Settings' Remote access card: a click only calls the view model.</summary>
internal sealed partial class RemoteAccessSection : UserControl
{
    public RemoteAccessSection()
    {
        InitializeComponent();
    }

    private RemoteAccessViewModel? Card => DataContext as RemoteAccessViewModel;

    private Control? _asker;

    // Focus follows the question: to "Keep it" when it opens, back to the row's Remove or the switch when it closes.
    private void OnRemove(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: RemoteDeviceItem device } button)
        {
            _asker = button;
            Card?.AskRemove(device.Id);
            Dispatcher.UIThread.Post(() => RemoteRemoveKeep.Focus(), DispatcherPriority.Loaded);
        }
    }

    // A retry that works hides its own button, so the focus goes to the switch.
    private void OnRetry(object? sender, RoutedEventArgs e) => Run(async c =>
    {
        await c.Refresh(CancellationToken.None).ConfigureAwait(true);
        if (c.HasStatus)
        {
            Dispatcher.UIThread.Post(() => RemoteToggle.Focus(), DispatcherPriority.Loaded);
        }
    });

    private void OnCopy(object? sender, RoutedEventArgs e) => Run(c => c.CopyTunnel(CancellationToken.None));

    private void OnKeep(object? sender, RoutedEventArgs e)
    {
        Card?.KeepDevice();
        var back = _asker;
        Dispatcher.UIThread.Post(() => back?.Focus(), DispatcherPriority.Loaded);
    }

    private void OnToggle(object? sender, RoutedEventArgs e) => Run(c => c.Toggle(CancellationToken.None));

    private void OnConfirmRemove(object? sender, RoutedEventArgs e)
    {
        _ = RemoteToggle.Focus();   // the question and the row are about to go
        Run(c => c.Remove(CancellationToken.None));
    }

    // A call that throws would end the process from an async void handler; the card shows an error instead.
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
#pragma warning disable CA1031 // why: any failure of a click must land on the card, never on the dispatcher
    private async void Run(Func<RemoteAccessViewModel, Task> call)
    {
        if (Card is not { } card)
        {
            return;
        }

        try
        {
            await call(card).ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            card.Crashed();
        }
    }
#pragma warning restore CA1031
#pragma warning restore MA0155
}
