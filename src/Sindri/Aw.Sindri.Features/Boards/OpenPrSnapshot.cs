namespace Aw.Sindri.Features.Boards;

/// <summary>The open PRs of the synced repos at one read.</summary>
/// <param name="Open">The open PRs, 'owner/name#42' in lower case.</param>
/// <param name="Repos">The repos the GitHub source reads, 'owner/name' in lower case: a PR of any other repo is never counted as closed.</param>
internal sealed record OpenPrSnapshot(IReadOnlySet<string> Open, IReadOnlySet<string> Repos);
