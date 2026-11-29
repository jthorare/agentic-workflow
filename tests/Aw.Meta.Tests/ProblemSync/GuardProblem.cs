namespace Aw.Meta.Tests.ProblemSync;

/// <summary>One open problem as the retry guard writes it (docs/hooks/retry-guard.md).</summary>
internal sealed record GuardProblem(
    string Hash,
    string Kind,
    string Resource,
    int Failures = 1,
    int Denies = 0,
    int Advisories = 0,
    string Tool = "Bash",
    string? Key = null,
    string? ErrorHash = null,
    int? DistinctErrors = null,
    string? PlantedErrorText = null);
