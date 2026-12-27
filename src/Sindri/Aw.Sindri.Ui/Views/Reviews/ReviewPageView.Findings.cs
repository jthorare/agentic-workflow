using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>Where the page stays when a review's findings arrive (<see cref="ReviewPageView"/>, continued; issue 6742).</summary>
internal sealed partial class ReviewPageView
{
    private ReviewFindingsViewModel? _findings;

    private void OnFindingsContext(object? sender, EventArgs e)
    {
        _findings?.Drawing -= OnFindingsDrawing;
        _findings = ReviewFindings.DataContext as ReviewFindingsViewModel;
        _findings?.Drawing += OnFindingsDrawing;
    }

    // The scroll holds the diff lines still when rows come in above them. With the button still in view the reader is at the top of the list, so the page
    // stays put instead, and the verdict and the list grow downward where they are seen.
    private void OnFindingsDrawing(object? sender, EventArgs e)
    {
        if (ReviewFindings.FindAncestorOfType<ScrollViewer>() is { } scroller
            && ReviewThisChange.TranslatePoint(new Point(0, ReviewThisChange.Bounds.Height), scroller) is { Y: >= 0 })
        {
            var offset = scroller.Offset;
            Dispatcher.UIThread.Post(() => scroller.Offset = offset, DispatcherPriority.Loaded);
        }
    }
}
