namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>One active chaos rule row displayed in the Time Strip.</summary>
/// <param name="Id">Rule identifier.</param>
/// <param name="Method">Matched HTTP method or wildcard.</param>
/// <param name="PathPattern">Matched path substring.</param>
/// <param name="Action">Chaos action kind.</param>
/// <param name="DelayMs">Delay duration in milliseconds when delaying.</param>
/// <param name="BarrierId">Barrier identifier when holding.</param>
#pragma warning disable MA0182 // why: used by TimeStripViewModel (wired by the stage shell PR)
internal sealed record TimeStripRuleRow(
    string Id,
    string Method,
    string PathPattern,
    TimeStripActionKind Action,
    int DelayMs = 0,
    string? BarrierId = null);
#pragma warning restore MA0182
