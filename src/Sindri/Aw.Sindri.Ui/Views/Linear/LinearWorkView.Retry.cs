using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Views.Linear;

// "Show more" and Retry (#5259): where the focus goes once the rows or the line change.
internal sealed partial class LinearWorkView
{
    private void OnShowMore(object? sender, RoutedEventArgs e) => _ = ShowMore();

    private void OnRetryList(object? sender, RoutedEventArgs e) => _ = Work?.RetryStrip();

    // A failed "Show more" says why at the top of the page: focus on the line's Retry brings it into view (#5259).
    private async Task ShowMore()
    {
        if (Work is not { } work)
        {
            return;
        }

        var rows = Shown(work);
        await work.ShowMore(() => LinearFocus.MayMove(this, LinearShowMore)).ConfigureAwait(true);
        if (work.ShowsReadProblem && Shown(work) == rows && LinearFocus.MayMove(this, LinearShowMore))
        {
            Dispatcher.UIThread.Post(() => LinearReadRetry.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }

    // A read that works takes the line's Retry away, whether that Retry asked for it or not: the focus it holds has to go somewhere.
    private void OnReadLineLeaving(object? sender, EventArgs e) => KeepFocusOf(LinearReadRetry);

    // The same for the choices line, which a failed list read takes away too (#5257).
    private void OnChoicesLineLeaving(object? sender, EventArgs e) => KeepFocusOf(LinearChoicesRetry);

    private void KeepFocusOf(Button retry)
    {
        if (retry.IsFocused)
        {
            Dispatcher.UIThread.Post(() => AfterRetry(retry), DispatcherPriority.Loaded);
        }
    }

    // The focus a Retry held goes to the failed read's Retry when that line shows, else to the first row, or to the first filter when there is no row.
    private void AfterRetry(Button retry)
    {
        if (Work is not { } work || !LinearFocus.MayMove(this, retry))
        {
            return;
        }

        if (work.ShowsReadProblem)
        {
            _ = LinearReadRetry.Focus(NavigationMethod.Tab);
            return;
        }

        // the first row the list draws; when the card draws them all, the card's row of the first
        var first = work.Mine.ShownRows.Concat(work.Teams.ShownRows).Concat(work.Mine.Rows).Concat(work.Teams.Rows).FirstOrDefault();
        if (first is not null)
        {
            FocusRow(first.Key, NavigationMethod.Unspecified, keepPlace: false);
        }
        else
        {
            OnFilterFocusRequested(this, EventArgs.Empty);
        }
    }

    private static int Shown(LinearWorkViewModel work) => work.Mine.Rows.Count + work.Teams.Rows.Count;
}
