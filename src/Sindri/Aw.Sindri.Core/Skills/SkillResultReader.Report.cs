using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Skills;

/// <content>The versioned 'report' of a result: how a step ended when there is no pull request to show it.</content>
public static partial class SkillResultReader
{
    private const int ReportTextBytes = 1024;

    // why: only 'done' completes the step; every other kind waits on the owner with its reason, and a report that can't be trusted completes nothing
    private static SkillResultDecision Reported(JsonElement root, JsonElement report, SkillResultInput input)
    {
        if (report.ValueKind != JsonValueKind.Object)
        {
            return Refused("report is not an object");
        }

        var fields = new SkillReport(
            Text(report, "kind") ?? string.Empty,
            Text(report, "summary") ?? string.Empty,
            Text(report, "question"),
            Text(report, "nextAction"),
            Text(report, "branch"),
            Text(report, "commit"));
        return ReportProblem(root, report, fields) is { } problem ? Refused(problem) : Decided(root, input, fields);
    }

    private static SkillResultDecision Decided(JsonElement root, SkillResultInput input, SkillReport report)
    {
        if (string.Equals(report.Kind, SkillReport.Done, StringComparison.Ordinal))
        {
            var facts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var output in input.Block.Outputs)
            {
                if (Output(root, input, output) is (var value, null))
                {
                    facts[SkillDescriptors.FactKeyOf(input.Block.Name, output.Key).Value] = value;
                }
            }

            return new SkillResultDecision(SkillResultKind.Complete, Reason: null, SkillReport.NoCodeOutcome, facts, Text: null, Error: null, Detail: null) { Report = report };
        }

        var question = report.Kind switch
        {
            SkillReport.Blocked => $"Blocked: {report.Summary} Next: {report.NextAction}",
            SkillReport.ReadyLocal => $"Ready locally, not published: {report.Summary} (branch {report.Branch} at {report.Commit})",
            _ => report.Question,
        };
        return Of(SkillResultKind.OwnerWaiting, SkillWaitReason.Question) with { Text = question, Report = report };
    }

    private static string? ReportProblem(JsonElement root, JsonElement element, SkillReport report)
    {
        if (report.Kind is not (SkillReport.Done or SkillReport.Waiting or SkillReport.Blocked or SkillReport.ReadyLocal))
        {
            return $"report.kind must be {SkillReport.Done}, {SkillReport.Waiting}, {SkillReport.Blocked} or {SkillReport.ReadyLocal}";
        }

        if (string.IsNullOrWhiteSpace(report.Summary))
        {
            return "report.summary is missing";
        }

        if (new[] { report.Summary, report.Question, report.NextAction, report.Branch, report.Commit }.Any(static t => t is not null && Encoding.UTF8.GetByteCount(t) > ReportTextBytes))
        {
            return $"report has a field over {ReportTextBytes} bytes";
        }

        // why: a result that names a pull request and also says there is none is not evidence for either
        if (!string.IsNullOrWhiteSpace(Text(root, "pr")) || NotEmpty(root, "prs"))
        {
            return "report contradicts the result's pr; write the pr or the report, not both";
        }

        return KindProblem(root, element, report);
    }

    private static string? KindProblem(JsonElement root, JsonElement element, SkillReport report) => report.Kind switch
    {
        SkillReport.Waiting when string.IsNullOrWhiteSpace(report.Question) => "report.question is missing",
        SkillReport.Blocked when string.IsNullOrWhiteSpace(report.NextAction) => "report.nextAction is missing",
        SkillReport.ReadyLocal when string.IsNullOrWhiteSpace(report.Branch) || report.Commit is null || !FullCommit.IsMatch(report.Commit) => "report.branch and a full report.commit are required",
        SkillReport.Done when new[] { report.Branch, report.Commit, Text(root, "branch"), Text(root, "commit") }.Any(static t => !string.IsNullOrWhiteSpace(t)) => "report.kind done names a change; an unpublished change is ready_local or blocked",
        SkillReport.Done when NotEmpty(element, "failedChecks") || NotEmpty(element, "remainingWork") => "report.kind done still lists failed checks or remaining work",
        _ => null,
    };

    private static bool NotEmpty(JsonElement element, string key) =>
        element.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0;

    private static SkillResultDecision Refused(string detail) =>
        Of(SkillResultKind.OwnerWaiting, SkillWaitReason.Unreadable, SindriErrors.SkillResultUnreadable, detail);

    [GeneratedRegex("^[0-9a-f]{40}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FullCommit { get; }
}
