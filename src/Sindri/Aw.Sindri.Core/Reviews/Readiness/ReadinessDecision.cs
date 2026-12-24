namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// The one readiness decision for an exact input (issue 5222, PR 2). Ready only with no hold. Holds are sorted by code
/// (ordinal), so the same input always gives the same decision. Nothing acts on it yet: drafts stay drafts.
/// </summary>
/// <param name="InputDigest">sha256 over the policy revision and every input's digest: the decision's key.</param>
/// <param name="RepoId">The repository's immutable forge id.</param>
/// <param name="Number">The pull request number.</param>
/// <param name="BaseTip">The base tip decided on.</param>
/// <param name="MergeBase">The merge base decided on, or null.</param>
/// <param name="Head">The head decided on.</param>
/// <param name="DiffDigest">The diff decided on, or null when it couldn't be read whole.</param>
/// <param name="PolicyRevision">The policy revision decided under.</param>
/// <param name="Ready">Whether there is no hold.</param>
/// <param name="Holds">Every hold, sorted by code.</param>
/// <param name="ObservationDigest">The forge reading's digest.</param>
/// <param name="BotVerdict">The review that carried the clean bot verdict, or null.</param>
/// <param name="DecidedAt">When.</param>
/// <param name="Generation">The recheck generation that recorded it (PR 14), or null for an unfenced read and every older line. Not
/// part of <paramref name="InputDigest"/>: a reader orders fenced records by it, so a stalled older read landing late never wins.</param>
public sealed record ReadinessDecision(
    string InputDigest,
    long RepoId,
    int Number,
    string BaseTip,
    string? MergeBase,
    string Head,
    string? DiffDigest,
    int PolicyRevision,
    bool Ready,
    IReadOnlyList<ReadinessHold> Holds,
    string ObservationDigest,
    BotVerdictEvidence? BotVerdict,
    DateTimeOffset DecidedAt,
    long? Generation = null);
