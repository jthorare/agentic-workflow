using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Connections;

namespace Aw.Sindri.Ui.Views.Connections;

#pragma warning disable MA0182 // why: RemoteHostsSection.axaml places it in a data template, which the analyzer cannot see
/// <summary>A remote host's row: each button runs its row's action once; Forget asks first.</summary>
internal sealed partial class RemoteHostRowView : UserControl
{
    public RemoteHostRowView()
    {
        InitializeComponent();
    }

    private RemoteHostRowViewModel? Row => DataContext as RemoteHostRowViewModel;

    private void OnConnect(object? sender, RoutedEventArgs e) => _ = Row?.Connect(CancellationToken.None);

    private void OnDisconnect(object? sender, RoutedEventArgs e) => _ = Row?.Disconnect(CancellationToken.None);

    private void OnUse(object? sender, RoutedEventArgs e) => Row?.Use();

    private void OnForget(object? sender, RoutedEventArgs e) => Row?.AskForget();

    private void OnConfirmForget(object? sender, RoutedEventArgs e) => _ = Row?.ConfirmForget(CancellationToken.None);

    private void OnKeep(object? sender, RoutedEventArgs e) => Row?.KeepHost();
}
#pragma warning restore MA0182
