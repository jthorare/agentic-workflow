namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The written file. Its steps are not approved by this.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="Path">The new file.</param>
/// <param name="Hash">The hash of its steps, which an approval names.</param>
public sealed record WriteWorkshopDraftResponse(string Repo, string Path, string Hash);
