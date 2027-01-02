namespace Aw.Sindri.Contracts.Reviews;

/// <summary>POST /sindri/reviews/repos's answer.</summary>
/// <param name="Repo">owner/name.</param>
/// <param name="Changed">False when the profile already had it.</param>
public sealed record ReadPullsSaved(string Repo, bool Changed);
