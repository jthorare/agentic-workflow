using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.DigestPlans;

/// <summary>One thing that waits on the owner when a digest is made (issue 5255), from Home or the needs-you list.</summary>
/// <param name="Key">The row's id (named Key because a raw string id may not sit in a public signature, AW1001).</param>
/// <param name="Mark">A short hash of the row and the version of its ask: the same ask keeps its mark, a changed one gets a new one.</param>
/// <param name="FailureOf">What failed ('service:&lt;name&gt;', 'workflow:&lt;slug&gt;' for a scheduled run, or the row's own id for anything else), or null for a decision.</param>
/// <param name="Title">The row's title, already scrubbed.</param>
/// <param name="Repo">The repo it is about, or null.</param>
/// <param name="Project">The project its source names, or null.</param>
/// <param name="Since">When it started to need the owner.</param>
/// <param name="Route">The deep link to act on it.</param>
public sealed record DigestOpen(string Key, string Mark, string? FailureOf, string Title, RepoName? Repo, string? Project, DateTimeOffset Since, string Route);
