namespace Aw.BugFix.Features.AdvanceReproduce;

/// <summary>The advance reproduce: freeze the check and the failing baseline.</summary>
/// <param name="StateDirectory">The state directory.</param>
/// <param name="Evidence">The baseline run record (from run-test or run-ui).</param>
/// <param name="Check">The check file.</param>
/// <param name="WorkingDirectory">The checkout the check ran in.</param>
/// <param name="RedBase">The revision the red was cut from when its branch is stacked on another PR branch; null for a red cut from main.</param>
public sealed record AdvanceReproduceRequest(
    string StateDirectory,
    string Evidence,
    string Check,
    string WorkingDirectory,
    string? RedBase = null);
