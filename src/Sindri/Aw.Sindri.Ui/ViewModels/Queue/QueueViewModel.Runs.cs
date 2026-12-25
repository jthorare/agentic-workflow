using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Queue;

/// <summary>Home's Running panel also counts the workflow runs under way (<see cref="QueueViewModel"/>, continued; #6180): a run is no queue item.</summary>
internal sealed partial class QueueViewModel
{
    /// <summary>The workflow runs under way, at most five.</summary>
    public ObservableCollection<HomeRunViewModel> RunRows { get; } = [];

    /// <summary>How many workflow runs are under way.</summary>
    internal int RunCount { get; private set; }

    /// <summary>Shows the running runs of a read of the workflows.</summary>
    /// <param name="list">GET /sindri/workflows.</param>
    internal void ShowRuns(WorkflowList list)
    {
    }
}
