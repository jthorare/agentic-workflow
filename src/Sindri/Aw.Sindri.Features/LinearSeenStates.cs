using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features;

/// <summary>
/// What an earlier attempt of a 'linear_move_state' step saw. A step runs once per run, so a retry is a re-run: a new run whose trigger names the run it repeats. Its step compares Linear with the
/// state the earlier attempt stored in its output, so a person's change made since is a conflict, also when Sindri already synced that change.
/// </summary>
internal static class LinearSeenStates
{
    // why: each re-run names one run before it; the bound only stops a trigger chain that names itself
    private const int MostRuns = 50;

    /// <summary>Finds the state the newest earlier attempt saw the issue in.</summary>
    /// <param name="runs">The stored runs.</param>
    /// <param name="run">The run the step is in.</param>
    /// <param name="move">The step.</param>
    /// <param name="issue">The issue's key; what an attempt saw of another issue doesn't count.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Linear's id of the state; null when the run repeats no run, or no earlier attempt that is still stored saw the issue.</returns>
    internal static async ValueTask<Result<string?>> Before(IWorkflowRunStore runs, WorkflowRun run, LinearStateMove move, string issue, CancellationToken cancellationToken)
    {
        var at = run;
        for (var read = 0; read < MostRuns && Repeats(at.Trigger) is { } source; read++)
        {
            var rows = await runs.NodeRuns(source, cancellationToken).ConfigureAwait(false);
            if (rows.IsError)
            {
                return Unread(rows.Error);
            }

            if (Seen(rows.Value.FirstOrDefault(r => r.NodeId == move.Node && r.ItemIndex == move.Item)?.Output, issue) is { } seen)
            {
                return seen;
            }

            var earlier = await runs.Get(source, cancellationToken).ConfigureAwait(false);
            if (earlier.IsError)
            {
                return Unread(earlier.Error);
            }

            at = earlier.Value;
        }

        return Results.Success<string?>(value: null);
    }

    // why: retention may have removed the earlier run; then there is nothing to compare with but Sindri's stored issue, as on a first attempt
    private static Result<string?> Unread(Error error) =>
        string.Equals(error.Code, SindriErrors.GraphRunNotFound.Code, StringComparison.Ordinal) ? Results.Success<string?>(value: null) : Results.Failure<string?>(error);

    private static WorkflowRunId? Repeats(string trigger)
    {
        using var document = Parse(trigger);
        return document is not null
            && string.Equals(Field(document.RootElement, "kind"), WorkflowRunNumbers.Rerun, StringComparison.Ordinal)
            && Field(document.RootElement, "of") is { } of
            && WorkflowRunId.TryFrom(of, out var source)
            ? source
            : null;
    }

    private static string? Seen(string? output, string issue)
    {
        using var document = Parse(output);
        return document is not null
            && string.Equals(Field(document.RootElement, LinearStateMoved.IssueField), issue, StringComparison.Ordinal)
            && Field(document.RootElement, LinearStateMoved.SeenField) is { Length: > 0 } seen
            ? seen
            : null;
    }

    private static string? Field(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static JsonDocument? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)   // boundary: a stored output that was cut is not JSON and names no state
        {
            return null;
        }
    }
}
