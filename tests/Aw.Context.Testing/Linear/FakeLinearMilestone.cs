namespace Aw.Context.Testing.Linear;

/// <summary>A project milestone of the stateful fake Linear (issue 6110).</summary>
/// <param name="Id">The milestone id.</param>
/// <param name="ProjectId">The owning project id.</param>
/// <param name="Name">The milestone name.</param>
/// <param name="TargetDate">The target date ('yyyy-MM-dd'), or null.</param>
/// <param name="IssueKeys">The identifiers ('ENG-1') of issues in this milestone.</param>
public sealed record FakeLinearMilestone(string Id, string ProjectId, string Name, string? TargetDate, IReadOnlyList<string> IssueKeys);
