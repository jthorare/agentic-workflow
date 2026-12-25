using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Missions;

namespace Aw.Sindri.Ui.Views.Missions;

#pragma warning disable MA0182 // why: W27 mounts this view on the mission board; until then headless tests mount it
internal sealed partial class MissionMilestoneView : UserControl
{
    public MissionMilestoneView()
    {
        InitializeComponent();
    }

    private MissionMilestoneViewModel? Model => DataContext as MissionMilestoneViewModel;
    private void OnRetry(object? sender, RoutedEventArgs e) => _ = Model?.Retry(CancellationToken.None);
    private void OnOpenLinear(object? sender, RoutedEventArgs e) => _ = Model?.OpenInLinear(CancellationToken.None);
}
#pragma warning restore MA0182
