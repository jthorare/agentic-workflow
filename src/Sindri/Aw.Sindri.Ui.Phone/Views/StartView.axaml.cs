using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The form that starts an agent.</summary>
internal sealed partial class StartView : UserControl
{
    public StartView()
    {
        InitializeComponent();

        // why: a tap far down the page must show what came of it. The line is first on the page, so the top shows it from its first word,
        // also where the page is lower than the line
        StatusLine.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBlock.TextProperty)
            {
                Dispatcher.UIThread.Post(() => Page.Offset = default, DispatcherPriority.Loaded);
            }
        };
    }
}
