namespace Aw.Sindri.Contracts.Boards;

/// <summary>A proof of a repair as Sindri wrote it (issue 7049).</summary>
/// <param name="OldCommit">The commit before the repair.</param>
/// <param name="NewCommit">The commit with the repair.</param>
/// <param name="At">When its last run ended.</param>
/// <param name="Verdict">fixed, still-there, never-failed, comes-and-goes or cant-tell.</param>
/// <param name="Reason">What the verdict rests on.</param>
/// <param name="Pictures">The commits it has a picture of: old, new.</param>
public sealed record FixProofView(string OldCommit, string NewCommit, DateTimeOffset At, string Verdict, string Reason, IReadOnlyList<string> Pictures)
{
    /// <summary>The check that ran, a line per step.</summary>
    public IReadOnlyList<string> Steps { get; init; } = [];

    /// <summary>Who named the old commit by hand, or null.</summary>
    public string? OldNamedBy { get; init; }
}
