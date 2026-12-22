using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a Quick Action says afterwards, and what it redraws (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    private static string FormatWorkflowOutcome(string slug, WorkflowRunStarted started) => started.Status switch
    {
        "queued" => $"Queued {slug}",
        "skipped" when BoardText.Clean(started.Reason) is { Length: > 0 } reason => $"Skipped {slug}: {reason}",
        "skipped" => $"Skipped {slug}",
        _ => $"Started {slug}",
    };

    private void RaiseQuickActionChanged()
    {
        foreach (var prop in _quickActionProps)
        {
            OnChanged(prop);
        }
    }
}
