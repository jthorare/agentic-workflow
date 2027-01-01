namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>UI mirror of the D5 URL trust tier shown in the Time Strip header.</summary>
#pragma warning disable MA0182 // why: used by TimeStripViewModel (wired by the stage shell PR)
internal enum TimeStripTrustLevel
{
    Foreign = 0,
    Preview = 1,
    Owned = 2,
}
#pragma warning restore MA0182
