using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.ReadPullRequests;

/// <summary>Read a repo's pull requests: adds it to 'context.sources.github.repos' in the live profile. The one click of a board and of Reviews; a person or an agent session.</summary>
/// <param name="Repo">The GitHub repo, "owner/name".</param>
public sealed record ReadPullRequestsRequest(string Repo) : ICommand<ReadPullRequestsResponse>;
