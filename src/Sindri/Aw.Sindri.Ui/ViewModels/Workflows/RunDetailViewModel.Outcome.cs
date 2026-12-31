using Aw.Sindri.Contracts.Workflows;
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
        var (tone, word, glyph, toneWord, _) = RunStatus.Chip(run.Status, said?.Kind);
        (ChipWord, ChipGlyph, ChipToneWord) = (word, glyph, toneWord);
        (Status, Tone) = (run.Status, tone);
        OutcomeText = BoardText.Clean(said?.Text);
    }
}
