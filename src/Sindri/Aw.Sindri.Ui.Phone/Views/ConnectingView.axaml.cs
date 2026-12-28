using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The steps of a connect. It binds and holds no logic.</summary>
internal sealed partial class ConnectingView : UserControl
#pragma warning restore MA0182
{
    // The connect whose line was brought into view, so that it happens once and a person who scrolls away is left alone
    private object? _brought;

    public ConnectingView()
    {
        InitializeComponent();
        // why: the line has a size from the moment it shows, also when the screen is drawn with it already there
        Note.SizeChanged += (_, _) =>
        {
            if (Note.IsVisible && !ReferenceEquals(_brought, DataContext))
            {
                _brought = DataContext;
                // why: at large text the line stands under the page's edge, and the page knows its full height only after this layout
                Dispatcher.UIThread.Post(Note.BringIntoView, DispatcherPriority.Background);
            }
        };
    }
}
