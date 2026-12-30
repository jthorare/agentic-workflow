using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Views.Workshop;

/// <summary>Compact Option/Alt X-Ray trace overlay for the Workshop page (row 122).</summary>
internal sealed partial class WorkshopXrayOverlay : UserControl
{
    public WorkshopXrayOverlay()
    {
        InitializeComponent();
    }

    private WorkshopXrayViewModel? Model => DataContext as WorkshopXrayViewModel;

    private void OnRefresh(object? sender, RoutedEventArgs e) => _ = Model?.Refresh();

    private void OnClose(object? sender, RoutedEventArgs e) => Model?.Close();
}
