using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

/// <summary>The bar above a tried app.</summary>
internal sealed partial class TryBar : UserControl
{
    public TryBar()
    {
        InitializeComponent();
    }

    private TryItViewModel? Trying => DataContext as TryItViewModel;

    private void OnBack(object? sender, RoutedEventArgs e) => Trying?.Back();

    private void OnStop(object? sender, RoutedEventArgs e) => _ = Trying?.Stop();
}
