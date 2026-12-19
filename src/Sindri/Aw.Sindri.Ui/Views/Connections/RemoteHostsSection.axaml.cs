using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Connections;

namespace Aw.Sindri.Ui.Views.Connections;

#pragma warning disable MA0182 // why: ConnectionsPage.axaml places it, which the analyzer cannot see
/// <summary>The Remote hosts section: Add (or Enter in the box) connects the typed host; Use this computer points the app back at this computer.</summary>
internal sealed partial class RemoteHostsSection : UserControl
{
    public RemoteHostsSection()
    {
        InitializeComponent();
    }

    private RemoteHostsViewModel? Section => DataContext as RemoteHostsViewModel;

    private void OnAdd(object? sender, RoutedEventArgs e) => _ = Section?.Add(CancellationToken.None);

    private void OnUseThisComputer(object? sender, RoutedEventArgs e) => Section?.UseThisComputer();

    private void OnAddKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Section is { CanAdd: true } section)
        {
            e.Handled = true;
            _ = section.Add(CancellationToken.None);
        }
    }
}
#pragma warning restore MA0182
