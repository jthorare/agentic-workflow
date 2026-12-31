using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri wf switch &lt;run&gt; &lt;node&gt; [--item &lt;index&gt;]': asks a running 'run_agent' or 'run_skill' node to close its session and continue on another agent in the same worktree. It writes one
/// marker file in this process; the node's watch reads it. An agent switches at a turn boundary. Exit 0 asked, 2 refused or invalid.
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
        var active = address.Launches().LastOrDefault(files.IsOpen, address.Launch());
        if (active == address.PivotLaunch(NodeRunAddress.MaxPivots))
        {
            return await output.Error(SindriErrors.InvalidInput.With($"node '{node}' has reached its switch limit")).ConfigureAwait(false);
        }

        // why: the marker is per launch, and a timer follow-up has its own; say so instead of asking a closed session
        return files.IsOpen(active) && files.RequestSwitch(active)
            ? await output.Text($"asked: node '{node}' continues on another agent after its turn ends\n", 0).ConfigureAwait(false)
            : await output.Error(SindriErrors.InvalidInput.With($"run '{run}' has no open session for node '{node}' (fix: check 'sindri wf run-show {run}')")).ConfigureAwait(false);
    }
}
