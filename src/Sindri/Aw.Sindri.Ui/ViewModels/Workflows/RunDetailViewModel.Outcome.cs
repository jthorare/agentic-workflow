namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>How the run says it ended (<see cref="RunDetailViewModel"/>, continued).</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>The sentence the run ended with, or empty.</summary>
    public string OutcomeText => ErrorText.Length < 0 ? ErrorText : string.Empty;
}
