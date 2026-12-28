using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The form that starts an agent.</summary>
internal sealed partial class StartView : UserControl
{
    public StartView()
    {
        InitializeComponent();

        // why: a tap far down the page must show what came of it; after the layout, or the line has no place yet
        StatusLine.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBlock.TextProperty)
            {
                Dispatcher.UIThread.Post(StatusLine.BringIntoView, DispatcherPriority.Loaded);
            }
        };
    }
}
