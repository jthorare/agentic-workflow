using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Components;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// A failed run's header (#3304, spec §7.3): "Failed at {step}", Sindri's sentence, the fix (a command fix copies the command, the way the app's other Copy buttons do) and the engine's text under Details.
/// Every string is Sindri's; the app builds no sentence of its own.
/// </summary>
internal sealed class RunFailureViewModel : ObservableObject
{
    private readonly string? _command;
    private readonly Func<CancellationToken, Task>? _rerun;
    private readonly Func<CancellationToken, Task>? _runNewer;
    private readonly bool _hasLaterEdits;

    /// <summary>The header of one failed run.</summary>
    /// <param name="failure">The failed node run's failure, as served.</param>
    /// <param name="detail">The engine's text for Details: the run's error, else the node run's.</param>
    /// <param name="clipboard">Where the fix copies its command; null shows no copy button.</param>
    /// <param name="clock">The clock "Copied" times out on.</param>
    /// <param name="node">The id of the node that failed: a fix with only a label opens it.</param>
    /// <param name="rerun">Runs the run again from the failed step (#3204); null shows no such action.</param>
    /// <param name="revisions">The revision the run walked and the newer one the page shows, if any (#4787).</param>
    internal RunFailureViewModel(StepFailureView failure, string detail, IClipboard? clipboard, TimeProvider clock, string node, Func<CancellationToken, Task>? rerun = null, RerunRevision? revisions = null)
    {
        (_command, _rerun, Step) = (failure.FixCommand, rerun, failure.Step);
        revisions ??= new RerunRevision(0);
        (_runNewer, _hasLaterEdits, RerunNoteText, RunNewerText) = (revisions.Start, revisions.HasLaterEdits, revisions.NoteText, revisions.NewerText);
        HeadingText = Labels.WfFailedAt(failure.Step);
        SentenceText = failure.Sentence;
        DetailText = detail;
        Name = Labels.WfFailureName(HeadingText, SentenceText);
        Node = node;
        CalledRun = failure.CalledRun is { Length: > 0 } called ? called : null;   // served by Sindri (#4672); the app reads no run id out of the engine's text
        HasOpenFix = _command is not { Length: > 0 } && failure.FixLabel is { Length: > 0 };   // "Open Check": a label with no command
        OpenText = HasOpenFix ? failure.FixLabel! : string.Empty;   // why: HasOpenFix holds, so the label is set
        Fix = clipboard is not null && _command is { Length: > 0 } command
            ? new CopyAction(clipboard, clock, (failure.FixLabel ?? Labels.Copy) + " " + command, failure.FixLabel)
            : null;
    }

    private string Step { get; }

    /// <summary>"Failed at Check".</summary>
    public string HeadingText { get; }

    /// <summary>Sindri's sentence.</summary>
    public string SentenceText { get; }

    /// <summary>The copy fix: its label is the fix's words, then "Copied"; null when the fix has no command or there is no clipboard.</summary>
    public CopyAction? Fix { get; }

    /// <summary>The id of the node that failed.</summary>
    internal string Node { get; }

    /// <summary>The run the failed step called, when the step failed because that run did (#4656): the open button goes to it instead of the step. Null for any other failure.</summary>
    internal string? CalledRun { get; }

    /// <summary>True when the fix has a label but no command: its button opens the failed step, or the run the step called.</summary>
    public bool HasOpenFix { get; }

    /// <summary>The open button's words (the fix's label); empty with no such fix.</summary>
    public string OpenText { get; }

    /// <summary>Why the open button did not go to the run the step called ("That run's workflow was deleted."), shown under it; empty otherwise (#4672).</summary>
    public string OpenNote { get; internal set { Set(ref field, value); OnChanged(nameof(HasOpenNote)); OnChanged(nameof(CanOpen)); } } = string.Empty;

    /// <summary>False once the open button's reads said the run it goes to, or that run's workflow, is gone: the button stays and is off, and the line under it says why (#4672).</summary>
    public bool CanOpen => !HasOpenNote;

    /// <summary>True when there is a line under the open button.</summary>
    public bool HasOpenNote => OpenNote.Length > 0;

    /// <summary>True when the fix copies a command.</summary>
    public bool HasCopyFix => Fix is not null;

    /// <summary>True when the card offers "Re-run from here" on the failed step, a secondary action next to the fix (#3204).</summary>
    public bool CanRerun => _rerun is not null;

    /// <summary>True while a re-run's call is on the way; the action is off then.</summary>
    public bool IsRerunning { get; internal set { Set(ref field, value); OnChanged(nameof(RerunText)); OnChanged(nameof(CanPressRerun)); } }

    /// <summary>True when the action can be pressed.</summary>
    public bool CanPressRerun => !IsRerunning;

    /// <summary>The action's words: "Re-run {step}", or "Re-running…" while its call is on the way.</summary>
    public string RerunText => IsRerunning ? Labels.WfRerunBusy : Labels.WfRerunStep(Step);

    /// <summary>The button's accessible name: the visible "Re-run {step}" plus "from here", so the name holds the label (#4787).</summary>
    public string RerunName => Labels.WfRerunStepName(Step);

    /// <summary>True when the caption under the re-run button shows: only when a newer revision is saved, so there are edits the re-run leaves out (#4787), even when the card can't start that revision (#4825).</summary>
    public bool HasRerunNote => CanRerun && _hasLaterEdits;

    /// <summary>The caption under the re-run button: "Re-run uses revision 1, without your later edits", because a re-run keeps the run's revision (#4787).</summary>
    public string RerunNoteText { get; }

    /// <summary>True when a newer revision exists than the one the run walked and the card can start it (#4787).</summary>
    public bool ShowRunNewer => _runNewer is not null;

    /// <summary>The newer-revision button's words, "Run revision 2"; empty with no such button.</summary>
    public string RunNewerText { get; }

    /// <summary>Starts a fresh run of the newer revision, through the call Run now uses.</summary>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task RunNewer(CancellationToken cancellationToken) => _runNewer?.Invoke(cancellationToken) ?? Task.CompletedTask;

    /// <summary>Runs the run again from the failed step.</summary>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task Rerun(CancellationToken cancellationToken) => _rerun?.Invoke(cancellationToken) ?? Task.CompletedTask;

    /// <summary>The heading over the engine's text.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string DetailsHeading => Labels.WfFailureDetails;
#pragma warning restore CA1822, MA0041

    /// <summary>The engine's text, as served.</summary>
    public string DetailText { get; }

    /// <summary>The header's accessible name: heading and sentence.</summary>
    public string Name { get; }

    /// <summary>Copies the fix's command.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes once the clipboard answered.</returns>
    internal Task CopyFix(CancellationToken cancellationToken) => Fix is { } fix && _command is { } command ? fix.Run(command, cancellationToken) : Task.CompletedTask;
}
