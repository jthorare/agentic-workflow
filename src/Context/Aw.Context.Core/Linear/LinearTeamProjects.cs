namespace Aw.Context.Core.Linear;

/// <summary>The projects of one team, newest change first (issue 6102).</summary>
/// <param name="Projects">The projects read.</param>
/// <param name="More">Linear has more of them than were read.</param>
public sealed record LinearTeamProjects(IReadOnlyList<LinearTeamProject> Projects, bool More);
