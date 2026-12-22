using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Features.Boards;

/// <content>The run that succeeded without a pull request: a step reported done without code, so only the owner moves the card.</content>
internal sealed partial class BoardRunOutcomes
{
    private async ValueTask<Result<Outcome>> Decide(WorkflowRunId run, BoardRunTrigger started, CancellationToken cancellationToken)
    {
        var nodes = await runs.NodeRuns(run, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        return nodes.Value.Any(static n => n.Status == NodeRunStatus.Succeeded && ReportsDone(n.Output))
            ? new Outcome(BoardAutoMoveReasons.DoneWithoutCode)
            : await Move(run, started, cancellationToken).ConfigureAwait(false);
    }

    private static bool ReportsDone(string? output)
    {
        if (output is null || !output.Contains(SkillReport.NoCodeOutcome, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(output);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("outcome", out var outcome)
                && outcome.ValueKind == JsonValueKind.String
                && outcome.ValueEquals(SkillReport.NoCodeOutcome);
        }
        catch (JsonException)
        {
            return true;   // why: a cut output that names the outcome holds the card; a wrong hold costs a manual move, a wrong move claims work shipped
        }
    }
}
