namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a board card quick action does when invoked.</summary>
internal enum BoardCardQuickActionKind
{
    MoveToColumn,
    RunWorkflow,
    OpenLink,
    OpenIssue,
    ToggleHandsOff,
    OpenInRex,
    RemoveFromBoard,
    Wake,
}
