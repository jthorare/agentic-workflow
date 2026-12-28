namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A proof of a repair as Sindri wrote it (issue 7049).</summary>
/// <param name="OldCommit">The commit before the repair.</param>
/// <param name="NewCommit">The commit with the repair.</param>
/// <param name="At">When its last run ended.</param>
/// <param name="Verdict">fixed, still-there, never-failed, comes-and-goes or cant-tell.</param>
/// <param name="Reason">What the verdict rests on.</param>
/// <param name="Pictures">The commits it has a picture of: old, new.</param>
internal sealed record FixProofView(string OldCommit, string NewCommit, DateTimeOffset At, string Verdict, string Reason, IReadOnlyList<string> Pictures);
