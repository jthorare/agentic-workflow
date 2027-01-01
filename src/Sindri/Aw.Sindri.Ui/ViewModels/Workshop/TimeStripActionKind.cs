namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>UI mirror of the four Time Strip chaos actions.</summary>
#pragma warning disable MA0182 // why: used by TimeStripViewModel (wired by the stage shell PR)
internal enum TimeStripActionKind
{
    HoldUntil = 0,
    Delay = 1,
    Drop = 2,
    Duplicate = 3,
}
#pragma warning restore MA0182
