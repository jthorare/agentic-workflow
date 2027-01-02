namespace Aw.Sindri.Core.FixProofs;

/// <summary>One screen of a proof, and whether a person made its new picture the one to compare with.</summary>
/// <param name="BaselineKey">The screen's own name.</param>
/// <param name="DiffScore">How much of it changed, 0 to 1; null for a screen with no accepted picture yet.</param>
/// <param name="PageLintCount">How many layout faults it has.</param>
/// <param name="JudgeVerdict">What the command's judge said.</param>
/// <param name="AfterSha256">The new picture's SHA-256; null when the command wrote none.</param>
/// <param name="AcceptedAt">When a person accepted it.</param>
/// <param name="AcceptedBy">Who.</param>
/// <param name="BaselineSha256">The accepted picture's SHA-256.</param>
public sealed record ProofVisualBaselineSummary(
    string BaselineKey, double? DiffScore, int PageLintCount, string JudgeVerdict, string? AfterSha256 = null,
    DateTimeOffset? AcceptedAt = null, string? AcceptedBy = null, string? BaselineSha256 = null)
{
    /// <summary>Whether a person may make the new picture the one to compare with.</summary>
    /// <returns>True for a changed or new screen that looks right, has no layout fault, has a picture and is not accepted yet.</returns>
    public bool CanAccept() => AcceptedAt is null && AfterSha256 is not null && PageLintCount == 0 && ProofVisualRules.NeedsEyes(Report());

    /// <summary>What the proof command said about the screen.</summary>
    /// <returns>The report, without what a person said.</returns>
    public ProofVisualReport Report() => new(BaselineKey, DiffScore, PageLintCount, JudgeVerdict);
}
