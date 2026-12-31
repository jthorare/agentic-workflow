namespace Aw.Sindri.Contracts.Workflows;

/// <summary>What the report step of a 'pr-review' run answered (PrReviewReportBlock).</summary>
public sealed record ReviewRunResult(
    string Head,
    bool Moved,
    string Verdict,
    string? Reason,
    IReadOnlyList<ReviewRunFinding> Findings,
    int More,
    IReadOnlyList<string> Unread);
