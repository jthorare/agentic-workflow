namespace Aw.Sindri.Core.Workshop;

/// <summary>Inputs for triggering or reconciling a 'workshop_run' operation.</summary>
/// <param name="BoardKey">Optional board override (must match caller scope when caller is board-scoped).</param>
/// <param name="CapsuleKey">Required frozen capsule key.</param>
/// <param name="BaseRef">Base git ref or SHA (defaults to 'base').</param>
/// <param name="HeadRef">Head git ref or SHA (defaults to 'head').</param>
/// <param name="MissionKey">Optional mission key.</param>
/// <param name="StageTag">Optional stage tag (for example 'S1').</param>
/// <param name="AcceptanceKey">Optional acceptance criterion key (for example 'AC-1').</param>
/// <param name="OperationKey">Optional caller idempotency key (op_id).</param>
public sealed record WorkshopRunInput(
    string? BoardKey,
    string CapsuleKey,
    string BaseRef = "base",
    string HeadRef = "head",
    string? MissionKey = null,
    string? StageTag = null,
    string? AcceptanceKey = null,
    string? OperationKey = null);
