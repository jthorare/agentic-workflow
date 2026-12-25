namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The page's tab count (<see cref="AgentsPageViewModel"/>, continued; U11a T5, #4001).</summary>
internal sealed partial class AgentsPageViewModel
{
    /// <summary>True while <see cref="NavCount"/> is the last read from before Sindri stopped.</summary>
    public bool IsNavCountStale { get; private set => Set(ref field, value); }

    /// <summary>Sets the tab's count text and whether it is stale; the shell's counts partial calls it with the status' live figure, or empty when none is served.</summary>
    /// <param name="live">The text.</param>
    /// <param name="stale">True while Sindri isn't running and the last count is kept.</param>
    internal void ShowNavCount(string live, bool stale = false)
    {
        NavCount = live;
        IsNavCountStale = stale && live.Length > 0;
    }
}
