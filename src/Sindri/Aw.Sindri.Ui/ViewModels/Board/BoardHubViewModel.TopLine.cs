namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The board's top line: who waits first (<see cref="BoardHubViewModel"/>, continued; issue 6076).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The waiting card the top line names, or null when no card waits.</summary>
    public BoardCardViewModel? FirstWaiting => null;

    /// <summary>"2 more", or empty.</summary>
    public string MoreText => string.Empty;

    /// <summary>"2 running · 9 open".</summary>
    public string FactsText => string.Empty;

    /// <summary>What stands behind the two counts.</summary>
    public string FactsDetail => string.Empty;

    /// <summary>Opens a waiting card's panel.</summary>
    /// <param name="card">The card the line named when the press began.</param>
    internal void OpenWaiting(BoardCardViewModel? card)
    {
    }

    /// <summary>Opens the waiting card after the open one.</summary>
    internal void ShowNextWaiting()
    {
    }
}
