using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// When the open run is marked seen (<see cref="RunDetailViewModel"/>, continued; #5368): once per open, so a failed run leaves Home and a run's notes leave Needs you.
/// Opening a run that had ended is seeing it. A run that ends while its page is open is seen only with the window in front: until then the mark waits,
/// so a note is not cleared while the app sits in the tray. Leaving the page drops a waiting mark.
/// </summary>
internal sealed partial class RunDetailViewModel
{
    private string? _toMarkSeen;   // the run this open still has to mark
    private bool _wentOn;          // a read of this open found the run starting or live, so its end is news

    /// <summary>True while the window is shown, not minimised and active.</summary>
    internal bool InFront { get; private set; }

    /// <summary>Opens the run page on one run: reads it, and marks it seen once for this open when it has ended.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">Cancels the read and the mark.</param>
    /// <returns>A task that completes when the run is shown or the failure is.</returns>
    internal Task Open(Uri url, string runId, CancellationToken cancellationToken)
    {
        (_toMarkSeen, _wentOn) = (runId, false);
        return Read(url, runId, cancellationToken);
    }

    /// <summary>The window came forward or went away: coming forward sends a mark that waited for it.</summary>
    /// <param name="inFront">True while the window is shown, not minimised and active.</param>
    /// <returns>A task that completes when a waiting mark is sent.</returns>
    internal Task SetInFront(bool inFront)
    {
        InFront = inFront;
        var ended = Status.Length > 0 && !RunStatus.IsLive(Status) && !string.Equals(Status, "starting", StringComparison.Ordinal);
        return inFront && ended && _url is { } url && string.Equals(_toMarkSeen, Id, StringComparison.Ordinal) ? SendSeen(url, Id, CancellationToken.None) : Task.CompletedTask;
    }

    /// <summary>The run page was left: a mark that was not sent is not wanted.</summary>
    internal void ForgetSeen() => _toMarkSeen = null;

    // The read says neither whether the run has notes on Needs you nor whether it is a test run, so the mark goes for every ended run
    // and Sindri answers Marked=false when there was nothing to clear.
    private async Task MarkSeen(Uri url, WorkflowRunView run, CancellationToken cancellationToken)
    {
        if (!string.Equals(_toMarkSeen, run.Id, StringComparison.Ordinal))
        {
            return;
        }

        if (RunStatus.IsLive(run.Status))
        {
            _wentOn = true;
            return;
        }

        if (!_wentOn || InFront)
        {
            await SendSeen(url, run.Id, cancellationToken).ConfigureAwait(true);
        }
    }

    private async Task SendSeen(Uri url, string runId, CancellationToken cancellationToken)
    {
        _toMarkSeen = null;
        _ = await api.MarkWorkflowRunSeen(url, runId, cancellationToken).ConfigureAwait(true);   // best effort: a failed mark leaves the Home row and the notes, the page shows the run as read
    }
}
