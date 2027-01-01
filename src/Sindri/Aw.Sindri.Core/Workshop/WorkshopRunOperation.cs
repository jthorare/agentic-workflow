namespace Aw.Sindri.Core.Workshop;

/// <summary>Durable operation record returned by 'workshop_run' and 'workshop_result' (auto-merge is always false).</summary>
/// <param name="OperationKey">Durable idempotency operation key (op_id).</param>
/// <param name="BoardKey">Owning board key.</param>
/// <param name="RepoKey">Owning repo key.</param>
/// <param name="CapsuleKey">Target frozen capsule key.</param>
/// <param name="BaseRef">Base git ref or SHA.</param>
/// <param name="HeadRef">Head git ref or SHA.</param>
/// <param name="CheckDigest">Frozen SHA-256 check digest pinned to this run.</param>
/// <param name="MissionKey">Optional mission key to attach verdict to.</param>
/// <param name="StageTag">Optional stage tag.</param>
/// <param name="AcceptanceKey">Optional acceptance criterion key.</param>
/// <param name="Status">Lifecycle status (queued, running, completed, failed).</param>
/// <param name="AutoMergeAllowed">Always false; Workshop capsule runs never auto-merge.</param>
/// <param name="Verdict">Completed 3x base-red to 3x head-green verdict, or null while pending.</param>
/// <param name="QueuedAt">When the operation was queued.</param>
public sealed record WorkshopRunOperation(
    string OperationKey,
    string BoardKey,
    string RepoKey,
    string CapsuleKey,
    string BaseRef,
    string HeadRef,
    string CheckDigest,
    string? MissionKey,
    string? StageTag,
    string? AcceptanceKey,
    string Status,
    bool AutoMergeAllowed,
    string? Verdict,
    DateTimeOffset QueuedAt);
