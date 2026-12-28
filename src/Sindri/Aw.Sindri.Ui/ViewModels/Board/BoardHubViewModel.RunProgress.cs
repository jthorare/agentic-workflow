namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Live workflow run progress ticking and one-click run navigation (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>A card's "Open run" link was pressed: navigates to 'workflow-run/&lt;runId&gt;' on the Workflows page.</summary>
    internal event EventHandler<BoardWorkflowRunEventArgs>? WorkflowRunRequested;

    /// <summary>True when a card on the current board changes with the clock: a run is running, queued or waiting, or a line counts its minutes.</summary>
    public bool NeedsTick { get; private set => Set(ref field, value); }

    /// <summary>Opens the workflow run detail page ('workflow-run/&lt;runId&gt;') for the given run id.</summary>
    /// <param name="runId">The run id to open.</param>
    internal void RequestOpenWorkflowRun(string runId)
    {
        if (!string.IsNullOrWhiteSpace(runId))
        {
            WorkflowRunRequested?.Invoke(this, new BoardWorkflowRunEventArgs(runId.Trim()));
        }
    }

    /// <summary>Refreshes live elapsed times, heartbeat ages, and stale indicators on cards with active workflow runs.</summary>
    internal void TickRunProgress()
    {
        foreach (var card in _cards.Values)
        {
            if (card.HasActiveRun)
            {
                card.RefreshRunProgress();
            }

            if (card.LineCounts)
            {
                card.RefreshLine();
            }
        }

        // why: the live list copies the text, and this one counts minutes
        if (_cards.Values.Any(static c => c.SaysBackgroundWork))
        {
            ListAgentsAgain();
        }
    }
}
