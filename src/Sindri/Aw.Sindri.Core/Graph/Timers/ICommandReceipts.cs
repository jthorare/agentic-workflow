using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Timers;

/// <summary>
/// The receipts of 'command_gate' commands (issue 5555): one per run, node and loop item, written 'started' before the process starts.
/// A receipt nobody finished means the command may or may not have run: it reads 'unknown_interrupted'.
/// </summary>
public interface ICommandReceipts
{
    /// <summary>Writes the 'started' receipt. A node run has one receipt for ever.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The node.</param>
    /// <param name="itemIndex">The item's position, 0 outside a loop.</param>
    /// <param name="commandText">The command as shown, already redacted.</param>
    /// <param name="cwd">The folder it runs in.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when this call wrote it, false when the node run already has a receipt.</returns>
    public ValueTask<Result<bool>> Begin(WorkflowRunId run, NodeId node, int itemIndex, string commandText, string cwd, CancellationToken cancellationToken);

    /// <summary>Records how a 'started' command ended.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The node.</param>
    /// <param name="itemIndex">The item's position.</param>
    /// <param name="status">'succeeded', 'failed' or 'timed_out'.</param>
    /// <param name="exitCode">The exit code, or null when there is none.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Done.</returns>
    public ValueTask<Result<Unit>> Finish(WorkflowRunId run, NodeId node, int itemIndex, string status, int? exitCode, CancellationToken cancellationToken);

    /// <summary>Turns a node run's 'started' receipt into 'unknown_interrupted'.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The node.</param>
    /// <param name="itemIndex">The item's position.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The receipt's status after the change, or null when the node run has none.</returns>
    public ValueTask<Result<string?>> Interrupt(WorkflowRunId run, NodeId node, int itemIndex, CancellationToken cancellationToken);

    /// <summary>Turns every 'started' receipt into 'unknown_interrupted'; serve calls it before its worker starts.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>How many changed.</returns>
    public ValueTask<Result<int>> InterruptAll(CancellationToken cancellationToken);
}
