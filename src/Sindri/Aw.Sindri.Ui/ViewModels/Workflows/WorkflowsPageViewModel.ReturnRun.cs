using System.ComponentModel;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): the one hop back from a run opened through "Open that run" (#4672). The crumb of that run's page
/// goes back to the run the press came from, until the person goes anywhere else.
/// </summary>
internal sealed partial class WorkflowsPageViewModel
{
    private (string Run, string Slug, string Title, string Called)? _return;

    // why: the hop holds only while the page still shows the run it opened; another run on the same level ends it without a level change
    private (string Run, string Slug, string Title, string Called)? ReturnRun =>
        _return is { } back && IsRun && string.Equals(Run.Id, back.Called, StringComparison.Ordinal) ? back : null;

    /// <summary>The crumb's press on a run opened through "Open that run": back to the run the press came from.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>True once the way back ran (the parent run is shown, unless the person went elsewhere during its reads); false at once when this page was not opened that way: the crumb then goes up one level (<see cref="Back"/>).</returns>
    internal async Task<bool> ReturnToParentRun(CancellationToken cancellationToken)
    {
        if (ReturnRun is not { } back)
        {
            return false;
        }

        await Return(back.Run, back.Slug, cancellationToken).ConfigureAwait(true);
        return true;
    }

    /// <summary>The crumb's press, for the view: starts the way back to the parent run when there is one.</summary>
    /// <returns>True when the page is on its way back to the parent run; false when the crumb goes up one level as usual.</returns>
    internal bool GoBackToParentRun()
    {
        if (ReturnRun is null)
        {
            return false;
        }

        _ = ReturnToParentRun(CancellationToken.None);   // why: the reads answer with a Result and never throw, so the view does not wait for them
        return true;
    }

    private async Task Return(string run, string slug, CancellationToken cancellationToken)
    {
        await OpenWorkflow(slug, cancellationToken).ConfigureAwait(true);   // leaves the run level, which forgets the hop
        if (IsRuns && string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
        {
            await OpenRun(run, cancellationToken).ConfigureAwait(true);
        }
    }

    // Called once "Open that run" has put the page on the called run.
    private void RememberReturn(string parentRun, string parentTitle, string called)
    {
        ForgetReturn();
        var at = parentRun.IndexOf('@', StringComparison.Ordinal);   // a run id is "<slug>@<revision>:<n>"
        if (at <= 0 || !IsRun || !string.Equals(Run.Id, called, StringComparison.Ordinal))
        {
            return;   // the page is not on the called run (the person went elsewhere during its read): no hop
        }

        _return = (parentRun, parentRun[..at], parentTitle, called);
        PropertyChanged += ForgetReturnOnLeave;
        NotifyCrumb();
    }

    private void ForgetReturnOnLeave(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(IsRun), StringComparison.Ordinal) && !IsRun)
        {
            ForgetReturn();   // why: any way off the run's page is the person going elsewhere
        }
    }

    private void ForgetReturn()
    {
        if (_return is null)
        {
            return;
        }

        _return = null;
        PropertyChanged -= ForgetReturnOnLeave;
        NotifyCrumb();
    }
}
