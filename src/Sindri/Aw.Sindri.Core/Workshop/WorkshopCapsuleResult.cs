namespace Aw.Sindri.Core.Workshop;

/// <summary>Response payload returned by 'workshop_capsule'.</summary>
/// <param name="BoardKey">Scoped board key.</param>
/// <param name="RepoKey">Scoped repo key.</param>
/// <param name="Capsules">Matching capsules visible in scope.</param>
public sealed record WorkshopCapsuleResult(
    string BoardKey,
    string RepoKey,
    IReadOnlyList<WorkshopCapsuleItem> Capsules);
