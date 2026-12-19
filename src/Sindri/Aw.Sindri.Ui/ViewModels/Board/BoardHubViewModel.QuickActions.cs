using System.Text;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Clawban-style card Quick Action wiring and workflow dispatch (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private readonly HashSet<string> _activeWorkflowSlugs = new(StringComparer.OrdinalIgnoreCase);
    private bool _workflowsLoaded;

    private BoardCardQuickActionContext BuildQuickActionContext() =>
        new([.. AvailableColumns], _rawBindings, _activeWorkflowSlugs);

    private void RefreshCardQuickActions()
    {
        var context = BuildQuickActionContext();
        foreach (var card in _cards.Values)
        {
            card.SetQuickActionContext(context);
        }
    }

    private void UpdateActiveWorkflowSlugs(IReadOnlyList<WorkflowRowView> rows)
    {
        _activeWorkflowSlugs.Clear();
        foreach (var row in rows)
        {
            if (row.ActiveRevision is not null && !string.IsNullOrWhiteSpace(row.Slug))
            {
                _ = _activeWorkflowSlugs.Add(row.Slug);
            }
        }

        _workflowsLoaded = true;
    }

    private void ClearQuickActionWorkflows()
    {
        _activeWorkflowSlugs.Clear();
        _workflowsLoaded = false;
    }

    private async Task LoadAvailableWorkflowsForQuickActionsAsync(Uri url, string boardId, int read, CancellationToken cancellationToken)
    {
        if (_workflowsLoaded)
        {
            return;
        }

        var listed = await _api.Workflows(url, cancellationToken).ConfigureAwait(true);
        if (read != _reads || !string.Equals(_board, boardId, StringComparison.Ordinal) || listed.IsError)
        {
            return;
        }

        ApplyWorkflowList(listed.Value.Workflows ?? []);
    }

    private void ApplyWorkflowList(IReadOnlyList<WorkflowRowView> rows)
    {
        var slugs = rows
            .OrderByDescending(static w => w.ActiveRevision is not null)
            .ThenBy(static w => w.Slug, StringComparer.Ordinal)
            .Select(static w => w.Slug)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Patch.To(AvailableWorkflowSlugs, slugs);
        UpdateActiveWorkflowSlugs(rows);
        OnChanged(nameof(HasAvailableWorkflows));
        RefreshCardQuickActions();
    }

    private async Task<Result<WorkflowRunStarted>> RunCardWorkflowAsync(BoardCardViewModel card, string workflowSlug, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri is not connected");
        }

        var payload = new BoardCardWorkflowPayload(
            card.Id,
            card.Title,
            card.HasIssue ? card.IssueKey : null,
            card.PrimaryPr.Length > 0 ? card.PrimaryPr : null);
        var payloadJson = Encoding.UTF8.GetString(AwJson.Serialize(payload, SindriApiClient.Json));
        var started = await _api.StartWorkflowRun(url, workflowSlug, payloadJson, cancellationToken).ConfigureAwait(true);
        if (started.IsSuccess)
        {
            ScheduleFollowUpRefresh(url);
        }

        return started;
    }

    private string? NextColumnKey(string column)
    {
        for (var i = 0; i < Columns.Count - 1; i++)
        {
            if (string.Equals(Columns[i].Key, column, StringComparison.OrdinalIgnoreCase))
            {
                return Columns[i + 1].Key;
            }
        }

        return null;
    }
}
