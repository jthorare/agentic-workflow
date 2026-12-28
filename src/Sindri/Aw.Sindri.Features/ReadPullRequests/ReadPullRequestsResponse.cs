namespace Aw.Sindri.Features.ReadPullRequests;

/// <summary>The repo is in the profile now.</summary>
/// <param name="Repo">The GitHub repo, "owner/name".</param>
/// <param name="Changed">False when the profile already had it.</param>
public sealed record ReadPullRequestsResponse(string Repo, bool Changed);
