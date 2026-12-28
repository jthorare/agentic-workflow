namespace Aw.Sindri.Ui.Api.Search;

/// <summary>GET /sindri/search's answer (issue 6088).</summary>
/// <param name="PullRequests">The open pull requests found.</param>
/// <param name="Issues">The issues found.</param>
/// <param name="Failed">The sources Sindri could not read.</param>
internal sealed record SearchAnswer(IReadOnlyList<SearchPull> PullRequests, IReadOnlyList<SearchIssue> Issues, IReadOnlyList<string> Failed);
