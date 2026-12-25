namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The page's tab count (<see cref="AgentsPageViewModel"/>, continued; U11a T5, #4001).</summary>
internal sealed partial class AgentsPageViewModel
{
    /// <summary>True while <see cref="NavCount"/> is the last read from before Sindri stopped.</summary>
    public bool IsNavCountStale { get; }

    /// <summary>Sets the tab's count text; the shell's counts partial calls it with the status' live figure, or empty when none is served.</summary>
    /// <param name="live">The text.</param>
    internal void ShowNavCount(string live) => NavCount = live;
}
