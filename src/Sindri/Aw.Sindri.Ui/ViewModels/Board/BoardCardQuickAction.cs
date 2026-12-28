namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One column-aware quick action button or menu entry on a stored board card.</summary>
/// <param name="Kind">Which mutation or navigation the action executes.</param>
/// <param name="Label">Concise visible label on the pill or menu item.</param>
/// <param name="Tooltip">Plain-text explanation of what clicking it will do.</param>
/// <param name="TargetColumn">Destination column name for <see cref="BoardCardQuickActionKind.MoveToColumn"/>.</param>
/// <param name="WorkflowSlug">Workflow slug for <see cref="BoardCardQuickActionKind.RunWorkflow"/>.</param>
/// <param name="HandsOffValue">Desired Hands-off flag for <see cref="BoardCardQuickActionKind.ToggleHandsOff"/>.</param>
internal sealed record BoardCardQuickAction(
    BoardCardQuickActionKind Kind,
    string Label,
    string Tooltip,
    string? TargetColumn = null,
    string? WorkflowSlug = null,
    bool? HandsOffValue = null)
{
    /// <summary>True when this action dispatches a Sindri workflow run (disabled while Hands-off is on).</summary>
    internal bool IsAutomation => Kind == BoardCardQuickActionKind.RunWorkflow;

    /// <summary>True when this action may run on the given card right now.</summary>
    /// <param name="card">The target card.</param>
    /// <returns>False while another quick action is in flight, when Hands-off pauses automation, or when a Start is already under way or taken.</returns>
    internal bool IsEnabledFor(BoardCardViewModel card) =>
        !card.IsRunningQuickAction && !(IsAutomation && card.IsHandsOff) && (Kind != BoardCardQuickActionKind.Wake || card.CanWake);
}
