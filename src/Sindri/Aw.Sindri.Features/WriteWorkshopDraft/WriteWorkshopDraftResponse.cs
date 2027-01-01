namespace Aw.Sindri.Features.WriteWorkshopDraft;

/// <summary>The written file. Its steps are not approved by this.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="Path">The new file.</param>
/// <param name="Hash">The hash of its steps, which an approval names.</param>
internal sealed record WriteWorkshopDraftResponse(string Repo, string Path, string Hash);
