using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri wf switch &lt;run&gt; &lt;node&gt; [--item &lt;index&gt;]': asks a running 'run_agent' or 'run_skill' node to close its session and continue on another agent in the same worktree. It writes one
/// marker file in this process; the node's watch reads it. A node continues once. Exit 0 asked, 2 refused or invalid.
/// </summary>
internal static class WfSwitchCommand
{
    private const string Usage = "usage: sindri wf switch <run> <node> [--item <index>]";

    /// <summary>Runs the verb.</summary>
    /// <param name="args">The arguments after 'wf switch'.</param>
    /// <param name="services">The container, for the launch files.</param>
    /// <param name="output">Where the answer goes.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> Run(string[] args, IServiceProvider services, Output output)
    {
        ArgumentNullException.ThrowIfNull(args);
        var (run, node, item) = args switch
        {
            [var r, var n] => (r, n, 0),
            [var r, var n, "--item", var i] when int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var index) => (r, n, index),
            _ => (null, null, 0),
        };
        if (run is null || node is null || !WorkflowRunId.TryFrom(run, out var runId) || !NodeId.TryFrom(node, out var nodeId))
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        var address = NodeRunAddress.Of(runId, nodeId, item);
        var files = services.GetRequiredService<ILaunchFiles>();
        if (files.IsOpen(address.PivotLaunch()))
        {
            return await output.Error(SindriErrors.InvalidInput.With($"node '{node}' already continues on another agent, and a node continues once")).ConfigureAwait(false);
        }

        // why: the marker is per launch, and a timer follow-up has its own; say so instead of asking a closed session
        return files.IsOpen(address.Launch()) && files.RequestSwitch(address.Launch())
            ? await output.Text($"asked: node '{node}' continues on another agent once its session is closed\n", 0).ConfigureAwait(false)
            : await output.Error(SindriErrors.InvalidInput.With($"run '{run}' has no open session for node '{node}' (fix: check 'sindri wf run-show {run}')")).ConfigureAwait(false);
    }
}
