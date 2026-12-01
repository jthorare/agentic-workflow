using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a workflow's Delete (Workflows page spec §4.9, #3306): the ⋯ menu item, the confirm's three forms and the notice after.</summary>
internal static partial class Labels
{
    /// <summary>The header's ⋯ menu button, named for screen readers.</summary>
    internal const string WfMore = "More actions";

    /// <summary>The ⋯ menu's last item: opens the delete confirm. It never deletes on its own.</summary>
    internal const string WfDelete = "Delete…";

    /// <summary>The confirm's red button on an off workflow with no run going.</summary>
    internal const string WfDeleteYes = "Delete";

    /// <summary>The same button while its call is on the way.</summary>
    internal const string WfDeleteBusy = "Deleting…";

    /// <summary>The confirm's button that closes it and changes nothing. Focus starts on it.</summary>
    internal const string WfDeleteCancel = "Cancel";

    /// <summary>The same button in the run form: "Cancel" beside "Cancel the run" read as two cancels (#4659).</summary>
    internal const string WfDeleteClose = "Close";

    /// <summary>The active form's button: pauses the workflow, then the confirm shows its first form in place.</summary>
    internal const string WfDeletePause = "Pause";

    /// <summary>The in-flight form's button: opens the run that is still going.</summary>
    internal const string WfDeleteOpenRun = "Open the run";

    /// <summary>The in-flight form's second button: cancels the run that is still going, so the delete can go through (#4593).</summary>
    internal const string WfDeleteCancelRun = "Cancel the run";

    /// <summary>The Delete form's line after Cancel the run was accepted, while the run is still going: Delete is off until it has ended (#4659).</summary>
    internal const string WfDeleteRunWaiting = "Cancel sent. Waiting for the run to end.";

    /// <summary>The same line when the run is not among the runs the page loaded (it is on an older page that Show older runs has not read), so the page can't see it end: Delete is on again. A filter that hides the run's row does not make it this case.</summary>
    internal const string WfDeleteRunUnseen = "Cancel sent. The run isn't in the runs loaded here, so check it before you delete.";

    /// <summary>The same line when the run is among the runs loaded, on an older page, but its read by id failed just now, so the page can't see it end: Delete is on again (#4731).</summary>
    internal const string WfDeleteRunUnread = "Cancel sent. The run couldn't be read just now, so check it before you delete.";

    /// <summary>The same line once the run has ended: "The run was cancelled.", or how else it ended.</summary>
    /// <param name="status">The run's served status.</param>
    /// <returns>The sentence.</returns>
    internal static string WfDeleteRunEnded(string status) =>
        string.Equals(status, "cancelled", StringComparison.Ordinal) ? "The run was cancelled." : $"The run ended as {status}.";

    /// <summary>The run form's note when Cancel the run got no answer from Sindri: the cancel may have been sent (#4659).</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfDeleteCancelUnsure(Error error) => "Sindri didn't answer, so the cancel may have been sent; check the run before you press again. " + InstanceRefused(error);

    /// <summary>The off form's footer: the two keys.</summary>
    internal const string WfDeleteKeys = "Ctrl+Enter deletes · Esc closes";

    /// <summary>The confirm on an off workflow with no run going.</summary>
    /// <param name="name">The workflow's name.</param>
    /// <returns>The words.</returns>
    internal static string WfDeleteConfirm(string name) =>
        $"Delete {name}? Its runs stay readable on the Runs page. Its resources are deleted. You can't undo this.";

    /// <summary>The confirm on an active workflow (SND-GRAPH-114): it must be paused first.</summary>
    /// <param name="name">The workflow's name.</param>
    /// <returns>The words.</returns>
    internal static string WfDeleteActive(string name) => $"{name} is active. Pause it, then delete it.";

    /// <summary>The confirm while a run is going (SND-GRAPH-115). When this confirm's own Pause turned the workflow off, it says so: the person asked for a delete, not a pause (#4593).</summary>
    /// <param name="name">The workflow's name.</param>
    /// <param name="pausedHere">True when the confirm's Pause turned the workflow off.</param>
    /// <returns>The words.</returns>
    internal static string WfDeleteInFlight(string name, bool pausedHere) =>
        $"A run of {name} is still going. Delete it after the run ends." + (pausedHere ? " It is off now." : string.Empty);

    /// <summary>The pause form's note when Sindri said the workflow is active (SND-GRAPH-114) and the list, read again, still shows it off: Pause sent nothing (#4593).</summary>
    /// <param name="name">The workflow's name.</param>
    /// <returns>The sentence.</returns>
    internal static string WfDeletePauseStale(string name) => $"Sindri says {name} is active, but the list still shows it off, so nothing was paused. Press Pause again in a moment.";

    /// <summary>The pause form's note when the list could not be read again after a 114: Pause sent nothing (#4659).</summary>
    internal const string WfDeletePauseUnread = "Couldn't read the list again, so nothing was paused. Press Pause again.";

    /// <summary>The pause form's note when another read of the list started before this one answered, so its answer was dropped: Pause sent nothing (#4659).</summary>
    internal const string WfDeletePauseReplaced = "Another read of the list took this one's place, so nothing was paused. Press Pause again.";

    /// <summary>The pause form's note when the list, read again, no longer holds the workflow (#4659).</summary>
    /// <param name="name">The workflow's name.</param>
    /// <returns>The sentence.</returns>
    internal static string WfDeletePauseGone(string name) => $"{name} is no longer in the list, so there is nothing to pause. Close this.";

    /// <summary>The notice's close button, named for screen readers.</summary>
    internal const string WfDeletedDismiss = "Dismiss";

    /// <summary>The in-flight form's note when Sindri's answer did not name the run: Open the run is off.</summary>
    internal const string WfDeleteNoRunId = "Sindri didn't say which run is going, so Open the run is off. Find the run in this workflow's runs.";

    /// <summary>
    /// The notice after a delete, with no zero parts (#4545): "Deleted Nightly size check." alone when nothing was kept or freed, then "Its 12 runs are kept." when there are runs and
    /// "1.2 MB freed." when bytes were freed (1 MB is 1,000,000 bytes), then the owners whose resources stayed, with the purge command for each. An owner whose folder was moved aside and not put back (its entry has a
    /// note in brackets naming where the folder is) gets "move it back by hand", since a purge can't find it; the others get the purge command.
    /// </summary>
    /// <param name="name">The workflow's name, as the confirm said it.</param>
    /// <param name="runsKept">The runs that stay readable.</param>
    /// <param name="bytesFreed">The bytes the deleted resources held.</param>
    /// <param name="stayed">The owners whose resources could not be deleted.</param>
    /// <returns>The words.</returns>
    internal static string WfDeleted(string name, int runsKept, long bytesFreed, IReadOnlyList<string> stayed)
    {
        var parts = new List<string> { $"Deleted {name}." };
        if (runsKept > 0)
        {
            parts.Add(runsKept == 1 ? "Its 1 run is kept." : string.Create(CultureInfo.InvariantCulture, $"Its {runsKept} runs are kept."));
        }

        if (bytesFreed > 0)
        {
            parts.Add(bytesFreed < 100_000 ? "Under 0.1 MB freed." : string.Create(CultureInfo.InvariantCulture, $"{bytesFreed / 1_000_000.0:0.0} MB freed."));
        }

        var aside = stayed.Where(IsMovedAside).ToList();
        var plain = stayed.Where(static s => !IsMovedAside(s)).ToList();
        if (plain.Count > 0)
        {
            // one command per owner, each with the owner in it: 'sindri resources purge' takes one owner, and "<owner>" could not be typed as it stood (#4659)
            parts.Add("These resources stayed: " + string.Join(", ", plain) + ". Run " + string.Join(" and ", plain.Select(static o => $"'sindri resources purge {o}'")) + " to try again.");
        }

        if (aside.Count > 0)
        {
            parts.Add("Move these folders back by hand, a purge can't find them: " + string.Join("; ", aside) + ".");
        }

        return string.Join(' ', parts);
    }

    // why: the server writes an owner alone ("node:slug/id", no spaces) or followed by " (" and a note saying where its moved-aside folder is (DeleteWorkflowResponse's contract)
    private static bool IsMovedAside(string stayed) => stayed.Contains(" (", StringComparison.Ordinal);

    /// <summary>The list's notice when a delete was refused after its confirm was left (#4682): the confirm's "Couldn't delete the workflow.", naming the workflow, since it is no longer on screen.</summary>
    /// <param name="name">The workflow's name, as the confirm said it.</param>
    /// <param name="error">The refusal.</param>
    /// <returns>The words.</returns>
    internal static string WfDeleteAwayRefused(string name, Error error) => $"Couldn't delete {name}. " + InstanceRefused(error);

    /// <summary>The same notice when the delete got no answer from Sindri: it may have applied, and the list is read again.</summary>
    /// <param name="name">The workflow's name.</param>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfDeleteAwayUnsure(string name, Error error) => $"Sindri didn't answer, so {name} may have been deleted; check the list. " + InstanceRefused(error);

    /// <summary>The same notice for SND-GRAPH-114: the pause form's sentence, as one line.</summary>
    /// <param name="name">The workflow's name.</param>
    /// <returns>The sentence.</returns>
    internal static string WfDeleteAwayActive(string name) => $"Couldn't delete {name}: it is active. Pause it, then delete it.";

    /// <summary>The same notice for SND-GRAPH-115: the run form's sentence, as one line.</summary>
    /// <param name="name">The workflow's name.</param>
    /// <returns>The sentence.</returns>
    internal static string WfDeleteAwayInFlight(string name) => $"Couldn't delete {name}: a run of it is still going. Delete it after the run ends.";

    /// <summary>The same notice when the workflow was already gone (deleted from the CLI or another window).</summary>
    /// <param name="name">The workflow's name.</param>
    /// <returns>The sentence.</returns>
    internal static string WfDeleteAwayGone(string name) => $"{name} was already deleted.";

    /// <summary>The note in the confirm when Delete was refused for another reason or failed.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfDeleteRefused(Error error) => "Couldn't delete the workflow. " + InstanceRefused(error);
}
