using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>How the run says it ended (<see cref="RunDetailViewModel"/>, continued).</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>The sentence the run ended with, or empty.</summary>
    public string OutcomeText { get; private set { Set(ref field, value); OnChanged(nameof(HasOutcomeText)); } } = string.Empty;

    /// <summary>True when the run ended with a sentence.</summary>
    public bool HasOutcomeText => OutcomeText.Length > 0;

    // the header chip and the sentence; a run that succeeded and says the work was not done is not drawn as a success
    private void ShowStatus(WorkflowRunView run)
    {
        var said = run.Outcome;
        var undone = said is not null && string.Equals(run.Status, "succeeded", StringComparison.Ordinal) && !string.Equals(said.Kind, "done", StringComparison.Ordinal);
        var (glyph, word) = undone ? Labels.WfRunEnded(said!.Kind) : Labels.WfChip(run.Status);   // why: undone is true only with an outcome
        (ChipWord, ChipGlyph) = (word, glyph);
        (Status, Tone) = (run.Status, undone ? ChipTone.Neutral : RunStatus.Tone(run.Status));
        ChipToneWord = undone ? "neutral" : RunStatus.ToneWord(run.Status);
        OutcomeText = BoardText.Clean(said?.Text);
    }
}
