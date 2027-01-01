namespace Aw.Sindri.Core.Workshop;

/// <summary>One frozen Workshop capsule record with its SHA-256 check digest and latest verdict.</summary>
/// <param name="CapsuleKey">Capsule identifier.</param>
/// <param name="BoardKey">Owning board key.</param>
/// <param name="RepoKey">Owning repo key.</param>
/// <param name="CheckDigest">Frozen SHA-256 check digest.</param>
/// <param name="MissionKey">Optional attached mission key.</param>
/// <param name="StageTag">Optional mission stage tag (for example 'S1').</param>
/// <param name="AcceptanceKey">Optional acceptance criterion key (for example 'AC-1').</param>
/// <param name="Verdict">Latest 3x base-red to 3x head-green verdict, or null if not run yet.</param>
public sealed record WorkshopCapsuleItem(
    string CapsuleKey,
    string BoardKey,
    string RepoKey,
    string CheckDigest,
    string? MissionKey = null,
    string? StageTag = null,
    string? AcceptanceKey = null,
    string? Verdict = null);
