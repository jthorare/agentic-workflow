using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The review threads (#2980).</summary>
internal sealed partial class ReviewPageView
{
    private void OnToggleThread(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ReviewThreadViewModel thread })
        {
            thread.Toggle();
        }
    }
}
