namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>The written file. Its steps are not approved by this.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="Path">The new file.</param>
/// <param name="Hash">The hash of its steps.</param>
internal sealed record WrittenWorkshopDraftView(string Repo, string Path, string Hash);
