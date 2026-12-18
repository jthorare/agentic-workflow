using Aw.Context.Core.Engine;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Reads the Linear triage queue (GET /sindri/linear/triage, #5249): synced Linear issues in state type 'triage',
/// filtered by active local triage decisions/snoozes (expired snoozes resurface automatically), plus on-call auto-triage status.
/// </summary>
internal sealed class GetLinearTriageService(
    ILinearIssueFacts facts,
    ILinearItemLinks links,
    IApprovedProfile profiles,
    ILinearTriageStore store,
    TimeProvider clock) : IService<GetLinearTriageRequest, GetLinearTriageResponse>
{
    private const int PageLimit = 100;
    private const int MaxPages = 10;
    private static readonly string[] _triageStates = ["triage"];

    public async ValueTask<Result<GetLinearTriageResponse>> Handle(GetLinearTriageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var source = await facts.Source(cancellationToken).ConfigureAwait(false);
        if (source.IsError)
        {
            return source.Error;
        }

        var state = await store.Read(cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        var loaded = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var profile = loaded.IsSuccess ? loaded.Value?.Profile : null;
        var onCall = BuildOnCall(profile, source.Value.Viewer, state.Value.OnCallBaselineAt);
        var writeEnabled = HasWriteToken(profile);

        if (!source.Value.Connected)
        {
            return new GetLinearTriageResponse(Connected: false, source.Value.Viewer, writeEnabled, source.Value.Feed, onCall, [], SnoozedCount: 0);
        }

        var issues = await ReadAllTriageIssues(cancellationToken).ConfigureAwait(false);
        if (issues.IsError)
        {
            return issues.Error;
        }

        return await Shape(new QueueInputs(source.Value, writeEnabled, onCall, issues.Value, state.Value), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<IReadOnlyList<LinearIssueRowView>>> ReadAllTriageIssues(CancellationToken cancellationToken)
    {
        var filter = new LinearIssueFactsFilter(Team: null, Assignee: null, _triageStates, Project: null, Cycle: null, PageLimit);
        var rows = new List<LinearIssueRowView>();
        LinearIssuePosition? after = null;
        for (var pageNumber = 0; pageNumber < MaxPages; pageNumber++)
        {
            var page = await facts.Issues(filter, after, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            rows.AddRange(page.Value.Issues);
            if (!page.Value.More || page.Value.Issues.Count == 0)
            {
                break;
            }

            var last = page.Value.Issues[^1];
            after = new LinearIssuePosition(last.UpdatedAt, last.Record);
        }

        return rows;
    }

    internal static LinearTriageOnCallView BuildOnCall(SindriProfile? profile, LinearPersonView? viewer, DateTimeOffset? baselineAt)
    {
        var triage = profile?.Boards?.Triage;
        var (assigneeId, assigneeName) = AssigneeOf(triage, viewer);
        var repos = ReposOf(profile);
        return new LinearTriageOnCallView(
            Enabled: triage is { IsEnabled: true },
            Configured: triage is not null,
            AssigneeId: assigneeId,
            AssigneeName: assigneeName,
            BugLabelId: triage?.BugLabel,
            WorkflowSlug: triage?.EffectiveWorkflowSlug ?? BoardTriageSettings.DefaultWorkflowSlug,
            DestinationSummary: DestinationOf(triage, repos),
            LastBaselineAt: baselineAt);
    }

    private static (string? Id, string? Name) AssigneeOf(BoardTriageSettings? triage, LinearPersonView? viewer)
    {
        var assigneeId = !string.IsNullOrWhiteSpace(triage?.Assignee) ? triage.Assignee : viewer?.Id;
        var assigneeName = string.Equals(assigneeId, viewer?.Id, StringComparison.Ordinal) ? viewer?.Name : assigneeId;
        return (assigneeId, assigneeName);
    }

    private static List<string> ReposOf(SindriProfile? profile) =>
        profile?.Repos is { } repos ? [.. repos.Select(static r => r.Name)] : [];

    private async ValueTask<GetLinearTriageResponse> Shape(QueueInputs inputs, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var active = new List<LinearIssueRowView>(inputs.Rows.Count);
        var snoozed = 0;
        foreach (var row in inputs.Rows)
        {
            if (IsSuppressed(row.Key, inputs.State, now, out var isSnoozed))
            {
                snoozed += isSnoozed ? 1 : 0;
                continue;
            }

            active.Add(row);
        }

        var linked = await links.For([.. active.Select(static r => r.Record)], cancellationToken).ConfigureAwait(false);
        var byRecord = linked.IsSuccess ? linked.Value : new Dictionary<string, LinearIssueLinks>(StringComparer.Ordinal);
        LinearIssueRowView[] shaped = [.. active.Select(r => byRecord.TryGetValue(r.Record, out var hit) ? r with { Link = hit.Link, Pr = hit.Pr } : r)];
        return new GetLinearTriageResponse(Connected: true, inputs.Source.Viewer, inputs.WriteEnabled, inputs.Source.Feed, inputs.OnCall, shaped, snoozed);
    }

    private static bool HasWriteToken(SindriProfile? profile) =>
        profile?.Context is { } json
        && SettingsReader.Read(json) is { IsSuccess: true } settings
        && !string.IsNullOrWhiteSpace(settings.Value.Linear?.WriteToken);

    private static bool IsSuppressed(string key, LinearTriageStateSnapshot state, DateTimeOffset now, out bool snoozed)
    {
        snoozed = false;
        if (!state.Decisions.TryGetValue(key, out var record))
        {
            return false;
        }

        if (string.Equals(record.Action, LinearTriageActionKind.Snooze, StringComparison.Ordinal))
        {
            snoozed = record.SnoozeUntil is { } until && until > now;
            return snoozed;
        }

        return true;
    }

    private static string DestinationOf(BoardTriageSettings? triage, List<string> repos)
    {
        if (triage?.TeamRepos is { Count: > 0 } mapped)
        {
            return $"{mapped.Count} team mapping(s)";
        }

        if (!string.IsNullOrWhiteSpace(triage?.DefaultRepo))
        {
            return triage.DefaultRepo.Trim();
        }

        return repos.Count == 1 ? repos[0] : repos.Count == 0 ? "No repo configured" : "Ask owner (multiple repos)";
    }

    private sealed record QueueInputs(LinearSourceFacts Source, bool WriteEnabled, LinearTriageOnCallView OnCall, IReadOnlyList<LinearIssueRowView> Rows, LinearTriageStateSnapshot State);
}
