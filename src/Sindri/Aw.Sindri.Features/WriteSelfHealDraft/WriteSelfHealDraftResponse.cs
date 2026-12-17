namespace Aw.Sindri.Features.WriteSelfHealDraft;

/// <summary>What 'sindri self-heal draft' did.</summary>
/// <param name="Path">The draft's full path; null when the failure was an expected refusal and no draft was written.</param>
/// <param name="Created">True when this call wrote the draft, false when it was already there or skipped.</param>
/// <param name="Refusal">The expected refusal code the failure names, when that is why no draft was written; else null.</param>
public sealed record WriteSelfHealDraftResponse(string? Path, bool Created, string? Refusal);
