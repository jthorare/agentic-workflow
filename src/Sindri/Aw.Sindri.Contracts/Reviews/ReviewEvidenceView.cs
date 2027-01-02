namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One piece of evidence found for the head.</summary>
public sealed record ReviewEvidenceView(string Kind, string Label, string Path, string? Url, string MatchedBy, DateTimeOffset At);
