namespace Aw.Sindri.Features.Search;

/// <summary>What a search found. Titles and state names are other people's text: fenced for a session.</summary>
/// <param name="PullRequests">At most eight, the best first.</param>
/// <param name="Issues">At most eight, the best first.</param>
/// <param name="Failed">The sources that could not be read ("pull requests", "issues"); the others still answer.</param>
internal sealed record SearchResponse(IReadOnlyList<SearchPullView> PullRequests, IReadOnlyList<SearchIssueView> Issues, IReadOnlyList<string> Failed);
