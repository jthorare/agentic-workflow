namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The reads that events ask for (<see cref="BoardHubViewModel"/>, continued; issue 5742): a burst reads at once and one more time, not once per round.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The shortest time between two board reads that events ask for.</summary>
    internal static readonly TimeSpan EventReadGap = TimeSpan.FromSeconds(1);
}
