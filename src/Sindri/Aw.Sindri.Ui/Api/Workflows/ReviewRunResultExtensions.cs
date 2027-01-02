using System.Text.Json;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>Client-side interpretation of ReviewRunResult.</summary>
internal static class ReviewRunResultExtensions
{
    extension(ReviewRunResult)
    {
        /// <summary>The result of a run; null when the report step left none that can be read, as when the store cut it short.</summary>
        internal static ReviewRunResult? Read(WorkflowRunView run) =>
            run.Nodes.FirstOrDefault(static n => string.Equals(n.Node, "report",
                StringComparison.Ordinal))?.Output is { ValueKind: JsonValueKind.Object } output
            && output.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object
                ? Of(result)
                : null;

        /// <summary>True for a run that isn't over.</summary>
        internal static bool IsGoing(string status) => string.Equals(status, "running", StringComparison.Ordinal)
            || string.Equals(status, "queued", StringComparison.Ordinal) || string.Equals(status, "waiting", StringComparison.Ordinal);

        /// <summary>The pull request a run was started for; null when its trigger names none.</summary>
        internal static string? PullOf(WorkflowRunView run) =>
            run.Trigger is { ValueKind: JsonValueKind.Object } trigger && trigger.TryGetProperty("payload", out var payload)
                && payload.ValueKind == JsonValueKind.Object
                ? Text(payload, "pull")
                : null;
    }

    private static ReviewRunResult Of(JsonElement result) => new(
        Text(result, "head") ?? string.Empty,
        result.TryGetProperty("moved", out var moved) && moved.ValueKind == JsonValueKind.True,
        Text(result, "verdict") ?? string.Empty,
        Text(result, "reason"),
        [.. Items(result, "findings").Where(static f => f.ValueKind == JsonValueKind.Object).Select(Finding)],
        Number(result, "more") ?? 0,
        [.. Items(result, "unread").Where(static u => u.ValueKind == JsonValueKind.String).Select(static u => u.GetString() ?? string.Empty)]);

    private static ReviewRunFinding Finding(JsonElement found) =>
        new(Text(found, "path"), Number(found, "line"), Text(found, "severity") ?? string.Empty, Text(found, "text") ?? string.Empty, Text(found, "namedPath"), Number(found, "namedLine"), Text(found, "comment"));

    private static string? Text(JsonElement holder, string field) =>
        holder.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Number(JsonElement holder, string field) =>
        holder.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static JsonElement[] Items(JsonElement holder, string field) =>
        holder.TryGetProperty(field, out var list) && list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray()] : [];
}
