using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The form that starts an agent.</summary>
internal sealed partial class StartView : UserControl
{
    private bool _placing;

    public StartView()
    {
        InitializeComponent();
        LayoutUpdated += (_, _) => Place();

        // why: a tap far down the page must show what came of it. The line is first on the page, so the top shows it from its first word,
        // also where the page is lower than the line
        StatusLine.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBlock.TextProperty)
            {
                ShowTop();
            }
        };

        // why: at large text the reason stands at the top, far from the row that was tapped; a person who types stays where they are
        AgentNoteLine.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBlock.TextProperty && change.NewValue is not null && !_placing && IsAtTop(AgentNoteLine) && !PromptBox.IsFocused)
            {
                ShowTop();
            }
        };
    }

    private void ShowTop() => Dispatcher.UIThread.Post(() => Page.Offset = default, DispatcherPriority.Loaded);

    private bool IsAtTop(Control control)
    {
        var at = PageStack.Children.IndexOf(control);
        return at >= 0 && at < PageStack.Children.IndexOf(PromptBlock);
    }

    private void Place()
    {
        if (Root.Bounds.Height <= 0)
        {
            return;
        }

        // why: at large text the line is higher than Start itself, and under the page the two took half the screen
        var tall = WhereLine.DesiredSize.Height > StartButton.DesiredSize.Height;
        // why: a moved note loses its text and gets it back, which is not a new reason
        _placing = true;
        PlaceWords(tall);
        _placing = false;
        PlaceStart(tall);
    }

    // why: what turns Start off, and where it would start, are read before the form at large text
    private void PlaceWords(bool tall)
    {
        if (tall == IsAtTop(WhereLine))
        {
            return;
        }

        Control[] notes = [RepoNoteLine, AgentNoteLine, CommandBlock];
        foreach (var control in (Control[])[.. notes, WhereLine])
        {
            _ = ((Panel)control.Parent!).Children.Remove(control);   // why: each stands in a panel
        }

        if (tall)
        {
            PageStack.Children.InsertRange(PageStack.Children.IndexOf(PromptBlock), [.. notes, WhereLine]);
        }
        else
        {
            Choices.Children.AddRange(notes);
            ((Panel)StartButton.Parent!).Children.Add(WhereLine);
        }
    }

    // why: Start stays under the page while that leaves the page room for the prompt box at its highest, so that no part of the box and of the
    // cursor's line is hidden; else Start, with its line at normal text, scrolls with the page, which never has no height
    private void PlaceStart(bool tall)
    {
        var line = tall ? 0 : WhereLine.DesiredSize.Height + Foot.Spacing;
        var foot = StartButton.DesiredSize.Height + line + Foot.Margin.Top + Foot.Margin.Bottom;
        // why: the box's own height, not the lower one it has while the keyboard is up
        var highest = PromptBox.GetBaseValue(Layoutable.MaxHeightProperty).GetValueOrDefault(PromptBox.MaxHeight);
        Panel target = Root.Bounds.Height - foot >= highest ? Foot : PageStack;
        if (ReferenceEquals(StartButton.Parent, target))
        {
            return;
        }

        _ = ((Panel)StartButton.Parent!).Children.Remove(StartButton);   // why: it stands in one of the two panels
        target.Children.Add(StartButton);
        if (!tall)
        {
            _ = ((Panel)WhereLine.Parent!).Children.Remove(WhereLine);
            target.Children.Add(WhereLine);
        }

        Foot.IsVisible = ReferenceEquals(target, Foot);
    }
}
