using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Workflows;

#pragma warning disable MA0182 // why: ShellWindow.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The Workflows page, continued: the crumb follows the title's baseline (#2807), aligned when the title's or the crumb's size changes (#3655, #2899).</summary>
internal sealed partial class WorkflowsPage
{
    // A size change allows this many alignment passes: a part that moved looks again after the next layout, and a gap that never
    // settles under half a pixel (rounding at some scales) must not re-post forever, or the UI thread never goes idle.
    private const int CrumbPasses = 3;

    private TextBlock? _crumbText;
    private int _crumbPassesLeft;

    // The title's text or scale, or the crumb's text changed: the crumb follows the title's baseline. The first alignment does not wait for a size change.
    private void HookCrumb()
    {
        WorkflowsTitle.SizeChanged += OnCrumbSizeChanged;
        WorkflowsBack.SizeChanged += OnCrumbSizeChanged;
        _crumbPassesLeft = CrumbPasses;
        Dispatcher.UIThread.Post(AlignCrumbs, DispatcherPriority.Loaded);
    }

    private void UnhookCrumb()
    {
        WorkflowsTitle.SizeChanged -= OnCrumbSizeChanged;
        WorkflowsBack.SizeChanged -= OnCrumbSizeChanged;
    }

    // The crumb and the title change size when their words, the text scale or the page's width change, and a first arrange counts as one: SizeChanged covers each, a layout pass of some other control does not (#2899).
    private void OnCrumbSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        _crumbPassesLeft = CrumbPasses;
        AlignCrumbs();
    }

    // The stages follow the page's layout, not the crumb's: they stay on every layout pass.
    private void OnLayoutUpdated(object? sender, EventArgs e) => SizeStages();

    private void AlignCrumbs()
    {
        if (!WorkflowsBack.IsVisible)
        {
            return;
        }

        if (_crumbText is null || !WorkflowsBack.IsVisualAncestorOf(_crumbText))   // a re-applied template drops the old TextBlock: find the new one
        {
            _crumbText = WorkflowsBack.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
        }

        var moved = AlignCrumb(WorkflowsBack, _crumbText);
        moved |= AlignCrumb(WorkflowsCrumbSep, WorkflowsCrumbSep);
        if (moved && --_crumbPassesLeft > 0)
        {
            Dispatcher.UIThread.Post(AlignCrumbs, DispatcherPriority.Loaded);   // a moved part can shift the title: look again after that layout, until the gap is under half a pixel or the passes run out
        }
    }

    // Moves a top-aligned crumb part down by the gap between its text's baseline and the page title's (#2807).
    // Under half a pixel is left alone, so the layout it causes settles on the next pass.
    private bool AlignCrumb(Control part, TextBlock? text)
    {
        if (text is null || text.TranslatePoint(default, this) is not { } at || WorkflowsTitle.TranslatePoint(default, this) is not { } title)
        {
            return false;
        }

        var gap = title.Y + WorkflowsTitle.TextLayout.Baseline - (at.Y + text.TextLayout.Baseline);
        if (Math.Abs(gap) < 0.5)
        {
            return false;
        }

        var m = part.Margin;
        part.Margin = new Thickness(m.Left, m.Top + gap, m.Right, m.Bottom);
        return true;
    }
}
