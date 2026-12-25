using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Queue;

/// <summary>Home's Running panel also counts the workflow runs under way (<see cref="QueueViewModel"/>, continued; #6180): a run is no queue item.</summary>
internal sealed partial class QueueViewModel
{
    private int _runningItems;
    private int _withYouItems;

    /// <summary>The workflow runs under way, at most five.</summary>
    public ObservableCollection<HomeRunViewModel> RunRows { get; } = [];

    /// <summary>How many workflow runs are under way.</summary>
    internal int RunCount { get; private set; }

    /// <summary>Shows the running runs of a read of the workflows.</summary>
    /// <param name="list">GET /sindri/workflows.</param>
    internal void ShowRuns(WorkflowList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        List<HomeRunViewModel> running =
        [
            .. list.Workflows.SelectMany(static w => (w.Recent ?? [])
                .Where(static r => string.Equals(r.Status, "running", StringComparison.Ordinal))
                .Select(r => new HomeRunViewModel(r.Run, BoardText.Clean(w.Name)))),
        ];
        RunCount = running.Count;
        Patch.To(RunRows, [.. running.Take(PanelCap)]);
        SummarizeRunning();
    }

    // The panel's header and empty line count the items the last queue read put there and the runs under way.
    private void SummarizeRunning()
    {
        RunningHeader = Labels.RunningHeader(_runningItems + RunCount, _withYouItems);
        RunningEmpty = !HasProblem && _runningItems + _withYouItems + RunCount == 0 ? EmptyOr("running", Labels.QueueNothingRunning) : string.Empty;   // a failed read says so instead; a stalled card keeps a body
    }
}
