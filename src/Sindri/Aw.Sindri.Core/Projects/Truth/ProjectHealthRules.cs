namespace Aw.Sindri.Core.Projects.Truth;

/// <summary>The fixed rules behind the derived health, the one place their words and thresholds live (issue 3168). <see cref="Aw.Sindri.Core.Projects.TruthSources.ProjectTruths"/> decides with <see cref="IsOffTrack"/>; the peek prints <see cref="All"/>.</summary>
public static class ProjectHealthRules
{
    // why: "half or more" is two blocked PRs for every open one at least: blocked * 2 >= open
    private const int HalfDivisor = 2;

    /// <summary>The rules, the definition of a blocked PR first, then the levels worst to best.</summary>
    public static IReadOnlyList<ProjectHealthRule> All { get; } =
    [
        new(Level: null, "A PR is blocked when its CI is red, it can't merge, or a reviewer asked for changes. Drafts don't count, and a project with no open PR has no health."),
        new(ProjectTruthLevel.OffTrack, "Off track: half or more of the open PRs are blocked."),
        new(ProjectTruthLevel.AtRisk, "At risk: at least one open PR is blocked."),
        new(ProjectTruthLevel.Unknown, "CI not checked yet: no PR is blocked, but some have no CI result for their latest push."),
        new(ProjectTruthLevel.OnTrack, "On track: every open PR has a CI result and none is blocked."),
    ];

    /// <summary>True when the blocked PRs are half of the open ones or more.</summary>
    /// <param name="blocked">The blocked open PRs.</param>
    /// <param name="open">The open PRs.</param>
    /// <returns>True for off track.</returns>
    internal static bool IsOffTrack(int blocked, int open) => blocked * HalfDivisor >= open;
}
