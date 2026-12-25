using Aw.Sindri.Ui.Api.Boards;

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

    private RunOutcomeView? UndoneOutcome =>
        IsRunSucceeded && _latestRun?.Outcome is { } said && !string.Equals(said.Kind, "done", StringComparison.Ordinal) ? said : null;
}
