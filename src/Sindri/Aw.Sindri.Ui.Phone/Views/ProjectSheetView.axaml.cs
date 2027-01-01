using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Projects;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A project's page. It hands its links to the phone, which opens them in the browser.</summary>
internal sealed partial class ProjectSheetView : UserControl
{
    private readonly AvaloniaLauncher _browser;

    public ProjectSheetView()
    {
        InitializeComponent();
        _browser = new AvaloniaLauncher(() => TopLevel.GetTopLevel(this));
        // why: "Back" and "Remove" can be far from what answers them, and an answer out of view looks like a dead button
        BringUpWhenShown(DiscardQuestion);
        BringUpWhenShown(ProblemLine);
    }

    private static void BringUpWhenShown(Control answer) => answer.PropertyChanged += (_, e) =>
    {
        if (e.Property == Visual.IsVisibleProperty && answer.IsVisible)
        {
            Dispatcher.UIThread.Post(answer.BringIntoView, DispatcherPriority.Background);
        }
    };

    private void OnLink(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PhoneProjectLink link } && DataContext is PhoneProjectSheetViewModel sheet)
        {
            _ = sheet.Link.Open(link.Address, _browser.OpenUri);
        }
    }
}
