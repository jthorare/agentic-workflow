using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Queue;

/// <summary>Home's Running panel also counts the workflow runs under way (<see cref="QueueViewModel"/>, continued; #6180): a run is no queue item.</summary>
internal sealed partial class QueueViewModel
{
    private int _runningItems;
    private int _withYouItems;

    /// <summary>Workflow runs and board agents at work, at most five.</summary>
    public ObservableCollection<HomeRunViewModel> RunRows { get; } = [];

    /// <summary>How many workflow runs and board agents are at work.</summary>
    internal int RunCount { get; private set; }

    private List<HomeRunViewModel> _runs = [];
    private List<HomeRunViewModel> _agents = [];

    /// <summary>Shows the workflow runs currently under way.</summary>
    internal void ShowRuns(WorkflowList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        _runs = [.. list.Workflows.SelectMany(static w => (w.Recent ?? [])
            .Where(static r => string.Equals(r.Status, "running", StringComparison.Ordinal))
            .Select(r => new HomeRunViewModel(r.Run, BoardText.Clean(w.Name))))];
        ShowWork();
    }

    /// <summary>Shows working card agents outside the workflow and queue counts.</summary>
    internal void ShowBoardAgents(SessionList? sessions)
    {
        _agents = [.. (sessions?.Sessions ?? [])
            .Where(static s => s.BoardAgent && string.Equals(s.State, "running", StringComparison.Ordinal))
            .DistinctBy(static s => s.Ref, StringComparer.Ordinal)
            .Select(static s => new HomeRunViewModel(s.Ref, SessionPresentation.Title(s), s.ProviderLabel))];
        ShowWork();
    }

    private void ShowWork()
    {
        RunCount = _runs.Count + _agents.Count;
        Patch.To(RunRows, [.. _runs.Concat(_agents).Take(PanelCap)]);
        SummarizeRunning();
    }

    // The panel's header and empty line count the items the last queue read put there and the runs under way.
    private void SummarizeRunning()
    {
        RunningHeader = Labels.RunningHeader(_runningItems + RunCount, _withYouItems);
        RunningEmpty = _runningItems + _withYouItems + RunCount == 0 ? EmptyOr("running", Labels.QueueNothingRunning) : string.Empty;   // a stalled card keeps a body: the banner already says why
    }
}
