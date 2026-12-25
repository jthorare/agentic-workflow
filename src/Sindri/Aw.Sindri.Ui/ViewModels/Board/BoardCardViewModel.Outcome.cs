namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>How the latest run says it ended (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The sentence the run ended with, or empty.</summary>
    public string OutcomeText => _latestRun?.Error is { Length: 0 } none ? none : string.Empty;
}
