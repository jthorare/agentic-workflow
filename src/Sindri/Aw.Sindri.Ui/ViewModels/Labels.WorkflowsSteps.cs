using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the step editor's notes and field lines, and the notes on a run's step cards and Run now (#3682). Never a served sentence.</summary>
internal static partial class Labels
{
    /// <summary>The editor's command that reads the workflow again after it changed elsewhere.</summary>
    internal const string WfReload = "Reload";

    /// <summary>The editor's prompt when the workflow changed elsewhere: the edit was not saved and nothing is retried.</summary>
    internal const string WfEditChangedElsewhere = "This workflow changed elsewhere, so your edit was not saved. Reload to see the new version, then make the edit again.";

    /// <summary>The note on the run Run now opened instead of starting a second one.</summary>
    internal const string WfRunInFlight = "A run is already in flight.";

    /// <summary>Under a notification step's title and message on the run page: where it went.</summary>
    internal const string WfNotifySentTo = "Sent to the Sindri inbox";

    /// <summary>The button on a failed step's card on the run page.</summary>
    internal const string WfEditStep = "Edit step";

    /// <summary>The editor's note when an edit was refused or failed: the reason follows.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfEditRefused(Error error) => "Couldn't save the edit. " + InstanceRefused(error);

    /// <summary>The editor's note when Sindri did not answer an edit: it may have been saved.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfEditUnsure(Error error) => "Sindri didn't answer, so the edit may have been saved. Reload to check before you edit again. " + InstanceRefused(error);

    /// <summary>The editor's note when the workflow or the block list can't be read: the reason follows.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfEditLoadFailed(Error error) => "Couldn't read the workflow to edit. " + InstanceRefused(error);

    /// <summary>The editor's note when an edit was saved but the workflow can't be read again: the reason follows.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfEditSavedReloadFailed(Error error) => "The edit was saved, but the workflow couldn't be read again. Reload to see it. " + InstanceRefused(error);

    /// <summary>The line under a required field left empty.</summary>
    internal const string WfFieldNeeded = "This field is required.";

    /// <summary>The line under a number field that isn't a number.</summary>
    internal const string WfFieldNotNumber = "Enter a number.";

    /// <summary>The line under a boolean field that isn't true or false.</summary>
    internal const string WfFieldNotBoolean = "Enter true or false.";

    /// <summary>The line under an object field that isn't a JSON object.</summary>
    internal const string WfFieldNotObject = "Enter a JSON object, such as {\"key\": \"value\"}.";

    /// <summary>The button that runs a run again from one step (#3204).</summary>
    internal const string WfRerunFromHere = "Re-run from here";

    /// <summary>The failure card's re-run button, named for the step it re-runs from (#4787).</summary>
    /// <param name="step">The failed step's title.</param>
    /// <returns>The words.</returns>
    internal static string WfRerunStep(string step) => "Re-run " + step;

    /// <summary>The failure card's re-run button's accessible name: its visible words plus "from here" (#4787).</summary>
    /// <param name="step">The failed step's title.</param>
    /// <returns>The words.</returns>
    internal static string WfRerunStepName(string step) => WfRerunStep(step) + " from here";

    /// <summary>The line under the failure card's re-run button: a re-run keeps the run's revision, so an edit made since does not apply (#4787).</summary>
    /// <param name="revision">The revision the run walked.</param>
    /// <returns>The words.</returns>
    internal static string WfRerunKeepsRevision(int revision) => string.Create(CultureInfo.InvariantCulture, $"Re-run uses revision {revision}, without your later edits");

    /// <summary>The button that starts a fresh run of a newer revision than the failed run's (#4787).</summary>
    /// <param name="revision">The newer revision.</param>
    /// <returns>The words.</returns>
    internal static string WfRunNewerRevision(int revision) => string.Create(CultureInfo.InvariantCulture, $"Run revision {revision}");

    /// <summary>The same button while its call is on the way.</summary>
    internal const string WfRerunBusy = "Re-running\u2026";

    /// <summary>The note when a re-run was queued behind a run of the workflow that is still going.</summary>
    internal const string WfRerunQueued = "The re-run is queued: another run of this workflow is still going.";

    /// <summary>The note when a re-run was skipped because another run of the workflow is in flight.</summary>
    internal const string WfRerunSkipped = "The re-run was skipped: another run of this workflow is in flight.";

    /// <summary>The note when a re-run was refused or failed: the reason follows.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WfRerunRefused(Error error) => "Couldn't re-run from this step. " + InstanceRefused(error);

    /// <summary>What to say about a re-run's answer: why it was refused, that it waits or that it was skipped; empty for one that started.</summary>
    /// <param name="sent">The answer.</param>
    /// <returns>The words.</returns>
    internal static string WfRerunNote(Result<WorkflowRerunStarted> sent) =>
        sent.IsError ? WfRerunRefused(sent.Error)
        : sent.Value.Status switch
        {
            "started" => string.Empty,
            "queued" => WfRerunQueued,
            _ => WfRerunSkipped,
        };

    /// <summary>The line under a re-run's header: which run it re-ran and from which step. The run's own number opens that run.</summary>
    /// <param name="number">The source run's number ("3" of "check@1:3").</param>
    /// <param name="step">The step's title.</param>
    /// <returns>The words.</returns>
    internal static string WfRerunOf(string number, string step) => "Re-run of run #" + number + " from " + step;

    /// <summary>The chip of a step a re-run took from its source run instead of running it again (#4785); pressing it opens that run.</summary>
    /// <param name="number">The source run's number ("3" of "check@1:3").</param>
    /// <returns>The words.</returns>
    internal static string WfReusedFrom(string number) => "Reused from run #" + number;
}
