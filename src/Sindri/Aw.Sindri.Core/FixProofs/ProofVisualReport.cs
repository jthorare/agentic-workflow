namespace Aw.Sindri.Core.FixProofs;

/// <summary>What the proof command says about one screen.</summary>
/// <param name="BaselineKey">The screen's own name.</param>
/// <param name="DiffScore">How much of it changed, 0 to 1; null for a screen with no accepted picture yet.</param>
/// <param name="PageLintCount">How many layout faults it has.</param>
/// <param name="JudgeVerdict">'unchanged', 'looks-right', 'looks-off', 'sloppy' or 'unchecked'.</param>
public sealed record ProofVisualReport(string BaselineKey, double? DiffScore, int PageLintCount, string JudgeVerdict);
