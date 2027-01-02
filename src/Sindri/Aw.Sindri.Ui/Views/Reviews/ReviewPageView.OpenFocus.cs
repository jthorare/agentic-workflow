using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The focus a page asked for before its view existed (<see cref="ReviewPageView"/>, continued).</summary>
internal sealed partial class ReviewPageView
{
    // why: the view is built on its first measure (Deferred), which can come after FocusOnOpen asked for the focus; the request is taken here
    private void TakeOpenFocus(ReviewPageViewModel page)
    {
        if (page.Focus.Region != ReviewFocusRegion.None)
        {
            Dispatcher.UIThread.Post(MoveFocus, DispatcherPriority.Loaded);
        }
    }
}
