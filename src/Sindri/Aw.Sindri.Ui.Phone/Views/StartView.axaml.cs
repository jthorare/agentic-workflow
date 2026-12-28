using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The form that starts an agent.</summary>
internal sealed partial class StartView : UserControl
{
    // why: the room the page must keep is counted in lines of the prompt, so that it follows the person's text size. It is never more than
    // the box grows to, and a page that keeps less than the box hides a part of it, with the cursor
    private const double PromptLines = 4;
    private const double LineOfText = 1.25;

    public StartView()
    {
        InitializeComponent();
        LayoutUpdated += (_, _) => PlaceStart();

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

    // why: Start stays under the page while that leaves the page its lines; else Start and its line scroll with the page, which never has no height
    private void PlaceStart()
    {
        var foot = StartButton.DesiredSize.Height + WhereLine.DesiredSize.Height + Foot.Margin.Top + Foot.Margin.Bottom + Foot.Spacing;
        Panel target = Root.Bounds.Height - foot >= Math.Min(PromptBox.MaxHeight, PromptLines * LineOfText * PromptBox.FontSize) ? Foot : PageStack;
        if (Root.Bounds.Height <= 0 || ReferenceEquals(StartButton.Parent, target))
        {
            return;
        }

        var from = (Panel)StartButton.Parent!;   // why: it stands in one of the two panels
        _ = from.Children.Remove(StartButton);
        _ = from.Children.Remove(WhereLine);
        target.Children.Add(StartButton);
        target.Children.Add(WhereLine);
        Foot.IsVisible = ReferenceEquals(target, Foot);
    }
}
