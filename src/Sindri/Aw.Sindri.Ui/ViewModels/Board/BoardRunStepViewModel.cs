namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One compact step pill in <see cref="BoardCardViewModel.RunSteps"/> inside the right Card Detail Panel.</summary>
/// <param name="Id">The workflow graph node id.</param>
/// <param name="Label">The human-readable step title or id.</param>
/// <param name="Status">The raw step status ('pending', 'running', 'waiting', 'succeeded', 'failed', 'skipped', 'cancelled').</param>
/// <param name="Glyph">Compact status glyph ('✓', '⚡', '⚠', '⏳', '✕', '○').</param>
/// <param name="DurationText">Formatted step duration (recorded or live elapsed), or empty when pending.</param>
/// <param name="IsSucceeded">True when the step succeeded.</param>
/// <param name="IsRunning">True when the step is actively running and healthy.</param>
/// <param name="IsWaiting">True when the step is waiting on the owner.</param>
/// <param name="IsStale">True when the step is running but quiet past the heartbeat threshold.</param>
/// <param name="IsFailed">True when the step failed.</param>
/// <param name="IsPending">True when the step has not started yet (or was skipped/cancelled).</param>
/// <param name="Tooltip">Tooltip describing step id, title, status, and duration.</param>
/// <param name="AccessibleName">Screen-reader label for the step pill.</param>
internal sealed record BoardRunStepViewModel(
    string Id,
    string Label,
    string Status,
    string Glyph,
    string DurationText,
    bool IsSucceeded,
    bool IsRunning,
    bool IsWaiting,
    bool IsStale,
    bool IsFailed,
    bool IsPending,
    string Tooltip,
    string AccessibleName)
{
    /// <summary>True when the step has a recorded or live elapsed duration to show.</summary>
    public bool HasDuration => DurationText.Length > 0;
}
