using System.Text.Json;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>What the report step of a 'pr-review' run answered (PrReviewReportBlock).</summary>
internal sealed record ReviewRunResult(string Head, bool Moved, string Verdict, string? Reason, IReadOnlyList<ReviewFindingViewModel> Findings, int More, IReadOnlyList<string> Unread)
{
    /// <summary>The result of a run; null when the report step left none that can be read, as when the store cut it short.</summary>
    internal static ReviewRunResult? Read(WorkflowRunView run) =>
        run.Nodes.FirstOrDefault(static n => string.Equals(n.Node, "report", StringComparison.Ordinal))?.Output is { ValueKind: JsonValueKind.Object } output
        && output.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object
            ? Of(result)
            : null;

    /// <summary>The verdict, the number of findings, and what was not read.</summary>
    internal string Words(bool current)
    {
        var parts = new List<string>
        {
            current ? Labels.ReviewVerdict(Verdict, Reason) : Labels.ReviewMadeFor(Head),
            Labels.ReviewCount(Findings.Count, partly: More > 0 || Unread.Count > 0),
        };
        if (More > 0)
        {
            parts.Add(Labels.ReviewMore(More));
        }

        if (Unread.Count > 0)
        {
            parts.Add(Labels.ReviewUnread(Unread));
        }

        return string.Join(' ', parts);
    }

    /// <summary>The pull request a run was started for; null when its trigger names none.</summary>
    internal static string? PullOf(WorkflowRunView run) =>
        run.Trigger is { ValueKind: JsonValueKind.Object } trigger && trigger.TryGetProperty("payload", out var payload) && payload.ValueKind == JsonValueKind.Object
            ? Text(payload, "pull")
            : null;

    private static ReviewRunResult Of(JsonElement result) => new(
        Text(result, "head") ?? string.Empty,
        result.TryGetProperty("moved", out var moved) && moved.ValueKind == JsonValueKind.True,
        Text(result, "verdict") ?? string.Empty,
        Text(result, "reason"),
        [.. Items(result, "findings").Where(static f => f.ValueKind == JsonValueKind.Object).Select(Finding)],
        Number(result, "more") ?? 0,
        [.. Items(result, "unread").Where(static u => u.ValueKind == JsonValueKind.String).Select(static u => u.GetString() ?? string.Empty)]);

    private static ReviewFindingViewModel Finding(JsonElement found) =>
        new(Text(found, "path"), Number(found, "line"), Text(found, "severity") ?? string.Empty, Text(found, "text") ?? string.Empty, Text(found, "namedPath"), Number(found, "namedLine"), Text(found, "comment"));

    private static string? Text(JsonElement holder, string field) =>
        holder.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Number(JsonElement holder, string field) =>
        holder.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static JsonElement[] Items(JsonElement holder, string field) =>
        holder.TryGetProperty(field, out var list) && list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray()] : [];
}
