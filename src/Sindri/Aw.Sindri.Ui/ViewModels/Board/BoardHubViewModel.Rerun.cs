using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Running a card's failed run again from its failed step (<see cref="BoardHubViewModel"/>, continued; issue 5976).</summary>
internal sealed partial class BoardHubViewModel
{
    private async Task<Result<WorkflowRerunStarted>> RerunFailedStepAsync(string runId, BoardFailedStep step, bool carryOn, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri is not connected");
        }

        var from = step.InLoop ? await LoopOfAsync(url, runId, step.Node, cancellationToken).ConfigureAwait(true) : step.Node;
        var sent = await _api.RerunWorkflowRun(url, runId, from, carryOn, cancellationToken).ConfigureAwait(true);
        if (sent.IsSuccess)
        {
            ScheduleFollowUpRefresh(url);
        }

        return sent;
    }

    // The engine refuses a step inside a for_each body, so the re-run starts at its for_each, as on the run page. When the graph can't be read the step itself is sent and the refusal names the for_each.
    private async Task<string> LoopOfAsync(Uri url, string runId, string node, CancellationToken cancellationToken)
    {
        var parts = runId.Split('@', ':');   // a run id is "<slug>@<revision>:<n>"
        if (parts.Length != 3 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var revision))
        {
            return node;
        }

        var read = await _api.WorkflowAt(url, parts[0], revision, cancellationToken).ConfigureAwait(true);
        return read.IsSuccess ? RunSpecRules.From(read.Value.Spec)?.ForEachOf(node) ?? node : node;
    }
}
