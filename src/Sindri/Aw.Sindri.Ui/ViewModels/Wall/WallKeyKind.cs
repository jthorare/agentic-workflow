namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>Kind of collision-free Wall keyboard action (boards spec PR 12).</summary>
internal enum WallKeyKind
{
    None,
    JumpSlot,
    StepPrev,
    StepNext,
    ToggleZoom,
    EscapePaneFocus,
}
