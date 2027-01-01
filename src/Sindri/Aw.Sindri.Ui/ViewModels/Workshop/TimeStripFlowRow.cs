namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>One observed network flow bar displayed in the Time Strip.</summary>
/// <param name="Id">Flow identifier.</param>
/// <param name="Method">Request method.</param>
/// <param name="Path">Request path.</param>
/// <param name="DurationMs">Measured duration in milliseconds.</param>
/// <param name="IsUncovered">True when the resource bypassed the local proxy or hit a Foreign origin.</param>
/// <param name="StateTag">Concise status badge (for example 200, HELD, Uncovered).</param>
#pragma warning disable MA0182 // why: used by TimeStripViewModel (wired by the stage shell PR)
internal sealed record TimeStripFlowRow(
    string Id,
    string Method,
    string Path,
    double DurationMs,
    bool IsUncovered,
    string StateTag);
#pragma warning restore MA0182
