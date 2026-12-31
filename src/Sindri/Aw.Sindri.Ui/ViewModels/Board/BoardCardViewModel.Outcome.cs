using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>How the latest run says it ended (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The sentence the run ended with, or empty.</summary>
    public string OutcomeText => BoardText.Clean(_latestRun?.Outcome?.Text);

    /// <summary>True when the run ended with a sentence.</summary>
    public bool HasOutcomeText => OutcomeText.Length > 0;

    /// <summary>True when the run succeeded and still says the work was not done; a word this build doesn't know counts too.</summary>
    internal bool EndedUndone => UndoneOutcome is not null;

    /// <summary>True while the card stands where a run that did not do the work left it.</summary>
    internal bool HoldsNextColumn => EndedUndone && _latestRun?.MovedSince != true;

    private RunOutcomeView? UndoneOutcome => _latestRun is { Outcome: { } said } run && said.Undone(run.Status) ? said : null;
}
